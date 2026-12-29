# hexide-mcp-server Specification

## Purpose
Define the automation server: an endpoint that lets an external agent inspect and drive a running IDE.

It exists because this is a visual tool, and a visual tool cannot be verified by its test suite alone. A
headless test proves a view model computed the right value; it does not prove the control rendered, that the
menu item is enabled, or that the panel is where anyone can reach it. The server closes that gap — the same
agent that wrote the code can open the IDE, drive it, and look at the result.

> **Currently a development tool.** The server is excluded from released builds, so a distributed binary
> opens no port. Making it a supported opt-in feature for end users is a decided direction rather than
> current behaviour, and the requirements below describe what ships today.

## Requirements

### Requirement: Ask running programs through the engine contract

Automation SHALL ask the Core running-program contract to recognise forms, observe activity after input,
and receive printed text (#4067). The interpreter-specific implementation SHALL remain beside the run engine
until it moves to its provider. The Immediate window and window selection SHALL use the same contract.
This separation SHALL preserve automation replies and the existing settle timing.

#### Scenario: No engine or no running program

- **WHEN** automation asks about a window with no program behind it
- **THEN** it finds no running form or activity to wait for, receives no printed text, and raises no exception

#### Scenario: Input starts program work

- **WHEN** an action starts work on a running form
- **THEN** automation observes activity through the contract at the existing dispatcher priority and polling interval
- **AND** printed text and the resulting reply retain their existing contents

### Requirement: Select a closed dropdown in one call

`interact` with `action: "select"` and an item value on a closed ComboBox SHALL open it through its expand provider, select through the existing item path, close it, and report that it opened the list first. A miss SHALL list available items and restore the closed state. Already-open lists SHALL retain their existing behaviour; disabled or hidden controls SHALL be refused before opening.

#### Scenario: Select from a closed list
- **WHEN** a caller selects an available item by text on a closed ComboBox
- **THEN** the item is selected and the list is closed, with the opening reported

#### Scenario: No item matches
- **WHEN** a caller selects missing text on a closed ComboBox
- **THEN** the refusal lists available items and the list remains closed

### Requirement: Discover archive projects and each project's own file
`get_project_info` SHALL include open archive projects in `projects`, with their container path, their
own `projectFile`, and `entries` listing stored entry paths, including folders and hidden entries.
`entryUris` SHALL pair each entry path with its opaque `archive-entry:` language-server URI.
Each ordinary project SHALL also report its own `projectFile`, which SHALL be null while the project has no
chosen home: never saved, or held only as a working copy.

#### Scenario: Discover archive entries with no VB6 project loaded
- **WHEN** only an archive project is open and the caller requests `get_project_info`
- **THEN** `projects` lists the archive, its own file and its entry paths
- **AND** the note explains that the top-level startup-project fields do not describe the archive

### Requirement: Archive automation paths preserve stored names
Archive entry paths SHALL start with `/` and join percent-escaped name segments with `/`, preserving
ordinal archive identity even when a name contains a slash or percent sign. These paths SHALL NOT be
filesystem paths or language-server URIs.

#### Scenario: An entry name contains a slash
- **WHEN** one archive entry is named `a/b.twin`
- **THEN** its automation path is `/a%2Fb.twin`, distinct from `b.twin` inside a folder named `a`

### Requirement: Open archive entries by their listed paths
`open_file` SHALL open an archive entry by its listed path in the existing container editor, without
writing files. Text previews SHALL use their opaque archive-entry URI for language servers. Its reply SHALL name the container path as `project` and
the entry path as `document`. The optional `project` SHALL select an archive by its container path,
file name or stored project name. Ambiguous matches SHALL refuse and list the matching containers
before opening anything.

#### Scenario: Two archives contain the same entry path
- **WHEN** `open_file` names an entry path present in two open archives without `project`
- **THEN** nothing opens and the reply lists both container paths
- **AND WHEN** the caller repeats the request with one container path as `project`
- **THEN** that archive's entry opens in the container editor and the reply names it

### Requirement: Carried file tab identities
`get_document_tabs` SHALL report a carried file tab's owner project name as `project` and its
carried document name as `document`, matching the identity returned by `open_file`.

#### Scenario: Two projects carry files of one name
- **WHEN** tabs are open for carried files of one name in two loaded projects
- **THEN** each tab reports that document name and its distinct project name

### Requirement: Archive tab identities and type
`get_document_tabs` SHALL report an archive entry tab with `type: archive`, `project` equal to its
container path and `document` equal to the entry path returned by `open_file`. It SHALL omit
`isModified` for these previews (true only for an edited, writable `.twin` source). The tab activation and closing tools SHALL accept
`archive` as a type filter.

#### Scenario: Two archive tabs show the same entry path
- **WHEN** two open archives have tabs showing the same entry path
- **THEN** both tabs report that path and their distinct container paths with type `archive`

#### Scenario: Activate an archive preview
- **WHEN** `activate_document_tab` names an archive tab's unique title with `type: archive`
- **THEN** the tab is brought to the front

### Requirement: open_file opens a project's own file
`open_file` SHALL open a project file by filename, including a group's `.vbg`, in the same
text tab as Project Explorer (editable for VB6 `.vbp`, read-only for group and add-in files). `project` SHALL disambiguate owners by name or project-file path.
A project with no chosen home SHALL offer no project file. A name matching nothing SHALL list available
project files alongside the existing member and archive guidance.

#### Scenario: Two project files share a name
- **WHEN** two loaded projects have files called `Example.vbp` and `open_file` names that file
- **THEN** the reply refuses the ambiguity and names the paths
- **AND** passing one path as `project` opens that owner's project-file tab

### Requirement: Refuse invalid archive caret locations before opening
A supplied archive caret location SHALL be validated before opening and shown when the inspector
attaches. Entries without a text preview SHALL refuse a caret location with the preview's reason.

#### Scenario: A caret location is beyond an entry's text
- **WHEN** `open_file` names a line past an archive entry's last line
- **THEN** nothing opens and the reply names the invalid line

### Requirement: Missing open-file names explain what can be opened
An `open_file` miss SHALL describe available ordinary documents and archive entries and point to
`get_project_info`. It SHALL name every open archive but at most 20 archive entries across them, and
SHALL count the entries it leaves out.

#### Scenario: An unknown entry in an open archive
- **WHEN** the caller requests a name matching nothing
- **THEN** the refusal lists the open archives and their available entry paths

#### Scenario: An archive with more entries than a miss names
- **WHEN** the caller requests a name matching nothing while the open archives hold 25 entries
- **THEN** the refusal names the first 20, says 5 more exist, and points to `get_project_info`

### Requirement: Breakpoint conditions through automation

`set_breakpoints` SHALL retain its required `name` and `lines` arguments and accept an optional
`conditions` map from 1-based file line to expression. It SHALL preserve existing conditions for kept lines whose keys are omitted,
and clear a condition only for an explicit blank expression through the breakpoint service's condition API.
The generated map schema SHALL advertise numeric keys with `propertyNames.pattern: ^[0-9]+$`.
The setter SHALL name expressions set or cleared. A condition key absent
from `lines` SHALL refuse the request before changing any breakpoint.
`get_breakpoints` SHALL retain `lines`, include `conditions` only when expressions exist, and name
conditional lines in its note. The setter's note SHALL also name conditional lines in the resulting state.

#### Scenario: Set and read a conditional breakpoint
- **WHEN** a caller sets `lines: [6]` with `conditions: {"6": "i = 3"}`
- **THEN** line 6 holds that expression and the getter returns it with a note naming line 6 as conditional

#### Scenario: Preserve conditions unless explicitly cleared
- **WHEN** a caller sets `lines: [6]` without conditions after line 6 held an expression
- **THEN** line 6 keeps its expression
- **AND WHEN** the caller supplies `conditions: {"6": ""}`
- **THEN** line 6 is unconditional and the reply names the cleared expression

#### Scenario: Refuse a condition without a breakpoint
- **WHEN** a caller sets `lines: [6]` with a condition for line 7
- **THEN** the reply explains that line 7 is not a breakpoint in `lines` and nothing changes

### Requirement: Advertised expansion has inspectable state

`inspect_element` SHALL report `expandCollapseState` wherever `expandCollapse` is advertised.
The automation peer's expand/collapse provider SHALL take precedence. Without that provider, a tree
node with children SHALL report `Expanded` or `Collapsed` from `IsExpanded`, a submenu from its open
state, and a context-menu or flyout owner from whether its popup is open on that control (#3742).

#### Scenario: Inspect a tree node before and after expanding
- **WHEN** a node with children is inspected before and after `interact expand`
- **THEN** its state changes from `Collapsed` to `Expanded`

#### Scenario: Inspect and expand a leaf tree node
- **WHEN** a leaf tree node is inspected
- **THEN** its native `LeafNode` state MAY be reported, but `expandCollapse` SHALL NOT be advertised
- **AND WHEN** `interact expand` targets it
- **THEN** the reply SHALL refuse with an explanation that it has nothing to show

#### Scenario: Inspect a popup owner
- **WHEN** a control owning a context menu or flyout is inspected with its popup closed, then open
- **THEN** its state changes from `Collapsed` to `Expanded`

### Requirement: Call stack replies summarise recursion and bound rows

`get_call_stack` SHALL collapse consecutive frames with identical procedure, module and line into one
row with `count`, and report the uncollapsed depth as `totalFrames`. It SHALL return deepest frames first
and accept optional positive `maxFrames`, defaulting to 200 collapsed rows. When rows are omitted, a note
SHALL report their number and explain how to request all rows. The tool description SHALL explain both
collapsing and the limit.

#### Scenario: Inspect deep recursion
- **WHEN** a paused stack contains thousands of consecutive identical caller frames
- **THEN** those callers occupy one row with their count, alongside the deepest and outermost frames
- **AND** `totalFrames` reports the full depth

#### Scenario: Expand a bounded stack
- **WHEN** the collapsed stack has more rows than `maxFrames`
- **THEN** the reply returns at most `maxFrames` rows and a note naming the omitted row count and a limit that includes all rows

### Requirement: Form inspection reports container z-order

`get_form_controls` SHALL list each container's children bottom first and give each control a
zero-based `zOrder`, including carried controls. Only rows with the same `container` are comparable;
an absent `container` means the form. The form itself and menus SHALL omit `zOrder`.
An open designer SHALL supply its live draw order; a closed designer SHALL use the model's
corresponding draw order. Inspecting one control SHALL report the same `zOrder` as the full list.

#### Scenario: Inspect after a stacking command
- **WHEN** Bring to Front or Send to Back reorders overlapping controls in an open designer
- **THEN** the next inspection reports their new order and positions within their container

#### Scenario: Inspect a loaded form with and without its designer
- **WHEN** an unchanged loaded form is inspected before and after opening its designer
- **THEN** each container's controls have the same order and `zOrder`

### Requirement: Line inspection and editing use endpoints

`move_control` SHALL refuse a Line before starting a designer drag, including when all position and size
arguments are omitted. Its error SHALL say nothing moved, explain that a Line has no `Left`, `Top`, `Width`
or `Height`, give the current `X1`, `Y1`, `X2` and `Y2` in the container's scale, and direct the caller to
`set_control_property` to edit them. `get_form_controls` SHALL retain the four numeric bounds fields at zero
for a Line, explain why, and direct the caller to the endpoints via `controlName` in the row note.
See [the Line measurements](../../../docs/vb6-fidelity-oracle/the-line-control.md) and [#5784](https://github.com/hexide-io/HexIDE/issues/5784).

#### Scenario: A caller tries to move or resize a Line
- **WHEN** `move_control` resolves a Line in an open designer
- **THEN** the reply refuses the call and reports its four endpoints and how to edit them
- **AND** the model, undo history and modified state remain as they were

#### Scenario: A caller inspects a Line
- **WHEN** `get_form_controls` returns a Line with the designer open or closed
- **THEN** the row keeps its numeric zero bounds and explains how to read the four endpoints
- **AND** any note about the designer failing to draw the component is also present

### Requirement: SSTab pages are addressable without pixels

`get_form_controls` SHALL report a zero-based `tab` for children of an SSTab, from its modelled
page lists, with the designer open or closed, and omit it for other containers. `zOrder` SHALL
compare children across the whole SSTab, rather than restarting on each tab, matching designer draw order.
Page membership for an array element SHALL use its indexed name.
For an SSTab named with `controlName`, inspection SHALL expose its selected `Tab` and `Tabs` count.
`set_control_property` SHALL accept `Tab` as a whole-number page index, switch the designer preview
and child positions through the existing page bookkeeping, and refuse indexes outside `0` to `Tabs - 1`
with the valid range. Unsupported saved child references SHALL be refused with the page and entry named
before any change. Other properties on a form HexIDE cannot save faithfully SHALL keep their existing
behaviour: set in the IDE and not written.
Selected `Tab` and `Tabs` rows SHALL follow alphabetical property order. Page switches SHALL retain the existing absence of a designer undo entry.

#### Scenario: Inspect and switch a saved SSTab
- **WHEN** a caller inspects an SSTab and sets its `Tab` to a valid index
- **THEN** the next inspection reports the selected index and each child's page membership, and an open designer shows that page

### Requirement: Form inspection includes carried controls

`get_form_controls` SHALL include controls carried as preserved blocks alongside modelled controls,
with their name, block type, container-relative pixel position and size, `carried: true`, and a note
explaining that HexIDE draws but does not model them, so they cannot be moved, sized or set.
`controlName` SHALL find a carried control without regard to case and return its row and note.

#### Scenario: Inspect a form containing view-only controls
- **WHEN** a caller lists controls on a form containing carried ImageCombos
- **THEN** the reply includes their carried rows alongside the modelled controls

#### Scenario: Inspect one carried control
- **WHEN** a caller names a carried control with `controlName`
- **THEN** the reply contains that row and its read-only note rather than a missing-control error

### Requirement: Automation identifies unreadable designer properties

Automation SHALL ask the form's format which properties it could not read from the companion file.
For each affected property, `get_form_controls` with `controlName` SHALL keep its row in order with
`settable: false`. The row SHALL retain any carried file text and otherwise use the Properties window's
localized `(binary)` value. Its note SHALL explain why the window shows that value and the property
cannot be set. A whole-form reply SHALL name the affected controls and properties in its note so the
caller can distinguish summary values from companion-file values.

#### Scenario: Set an unreadable property
- **WHEN** `set_control_property` resolves a property the format reports as unreadable
- **THEN** the reply names the addressed control and property and explains why the property is read-only
- **AND** the form is not changed or saved

#### Scenario: Inspect a form with no reported unreadable properties
- **WHEN** the format reports no unreadable properties or does not provide unreadable property names
- **THEN** `get_form_controls` returns the ordinary property rows and notes

### Requirement: A running form without menus omits its empty menu bar from discovery
`dump_visual_tree` SHALL omit a running form's empty internal menu bar when the form declares no menus,
with either value of `interactiveOnly`. A form with declared menus SHALL retain its menu bar under the
ordinary discovery rules (#3276).

#### Scenario: A form declares no menus
- **WHEN** a running form without menus is dumped with `interactiveOnly` true or false
- **THEN** no internal empty Menu node is listed

#### Scenario: A form declares a visible menu
- **WHEN** a running form with a visible menu is dumped with either value of `interactiveOnly`
- **THEN** its menu bar is listed

### Requirement: Code edits during a run explain the running snapshot

During a run, `set_file_content` and document-mode `type_text` SHALL edit without a reset prompt.
Replies SHALL explain when edits take effect and which line numbers can be stale. At a deferred
compile halt with editable lines, the note SHALL report the range, any line-count constraint and
what Continue does with the edit wherever the running snapshot is reported. Design-mode replies
and tool descriptions SHALL remain unchanged.

#### Scenario: Prepare the next run while paused
- **WHEN** a caller changes a module using `set_file_content` at a stop without editable lines
- **THEN** the edit succeeds, the run remains paused, and the reply explains that the edit takes effect at the next run
- **AND** the note says the break location and breakpoints keep the running code’s line numbers

#### Scenario: Edit in design mode
- **WHEN** a caller edits code with no run active
- **THEN** the reply contains no running-snapshot warning

#### Scenario: Edit at a deferred compile halt
- **GIVEN** a deferred compile halt with editable lines
- **WHEN** the caller edits the halted procedure with `set_file_content`
- **THEN** the edit reply and the note in `get_debug_state` name the module and its editable lines
- **AND** the notes explain any line-count constraint, that Continue compiles a confined edit, and that a refusal by the runtime repeats the halt
- **AND** the notes say other edits take effect at the next run

### Requirement: Debugger replies name documents edited during the run

Until an interpreter or external run ends, `get_debug_state` and `set_breakpoints` replies SHALL name
documents whose current code differs from their code at the start of the run, including edits outside
these tools, and explain the possible line mismatch. The current code is the latest code reported by
either the code window or the document model. A document added during a run SHALL remain named once it
reports an edit, since it has no starting code to compare.

#### Scenario: Inspect lines after an edit
- **WHEN** code changes during a run
- **THEN** debug-state and breakpoint replies name the changed document while its code differs from its starting code

#### Scenario: An edit undone during the run
- **WHEN** a document's code is changed during a run and then changed back to what it was when the run started
- **THEN** debug-state and breakpoint replies no longer name it

### Requirement: Offscreen state includes scroll clipping

`inspect_element` and `dump_visual_tree` SHALL report `isOffscreen: true` when a control's bounds
have no visible intersection with its enclosing scroll viewports and top-level client area, even
when its automation peer reports otherwise. A partially visible control SHALL remain onscreen
unless its peer reports it offscreen.

#### Scenario: A row lies inside the window but below its scroll viewport
- **WHEN** a control is wholly clipped by an enclosing scroll viewport
- **THEN** inspection and tree dumps report it offscreen
- **AND** scrolling it partly into view clears that state if its peer also reports it onscreen

### Requirement: Inspected popup bounds share the window coordinate space

`inspect_element` SHALL report `boundingRect` in device-independent client coordinates of the selected
window, including controls hosted in a separate popup top-level. If that rectangle cannot be related to
the window, it SHALL leave `boundingRect` unavailable (null or omitted) and explain the missing position
in `boundingRectNote`.

#### Scenario: Inspect a context-menu item away from the window origin
- **WHEN** a context menu opens at an offset inside the selected window and its item is inspected
- **THEN** its bounds include that offset and map into `take_snapshot` using the reported scale and offsets

### Requirement: Click updates pointer popup placement

A click SHALL update Avalonia's pointer placement position through the window's input before pressing.
A click's press SHALL cancel the tooltip timer started by its arrival, as a real mouse press does.

#### Scenario: Right-click opens a context popup

- **WHEN** `interact` right-clicks a control with a ContextMenu or ContextFlyout
- **THEN** the popup opens at the click point, subject to screen placement constraints

#### Scenario: Clicking a control with a tooltip

- **WHEN** `interact` clicks a control whose tooltip has a show delay
- **THEN** the arrival's tooltip remains closed after that delay

### Requirement: Removing a selected list or tree item SHALL report the resulting selection
`interact` with `remove_from_selection` SHALL clear a selected item in a single-selection list or tree,
report the resulting selection even when empty, and leave an unselected item unchanged with an explanation.
If the control keeps the item selected, it SHALL refuse and suggest `click` with `value: "ctrl"`.
A single-selection list's `add_to_selection` refusal SHALL name that verb and point to `select`.

#### Scenario: Clearing a watch row
- **WHEN** `remove_from_selection` targets the selected Watches tree row
- **THEN** the tree has no selected item and the reply says nothing is selected now

#### Scenario: Removing an unselected row
- **WHEN** the target list or tree row is not selected
- **THEN** the selection remains unchanged and the reply says the target was not selected

### Requirement: Inspection SHALL bound the values it reports
`inspect_element` SHALL cut each `dataContextMembers` value after 200 characters and a control's own `value`
after 4,000 characters, with a suffix stating which end was dropped, how many characters were dropped,
and the full length.
Non-project `TextDocument` buffers, including the Immediate window, SHALL retain their end, both as an
editor's `value` and as a reflected member. Other values SHALL retain their start. A cut document member
SHALL point to inspecting its editor for the last 4,000 characters; a cut editor value SHALL explain that
`inspect_element` has no paging. Both SHALL direct the caller to copy the displayed text to read all of it.
When members are cut, `dataContextNote`
SHALL count them and explain that inspecting a control showing one gives up to 4,000 characters as its `value`,
joined to any existing note. With no members cut it SHALL add no truncation sentence.

#### Scenario: A templated card's long members
- **WHEN** a card's text owns a DataContext with two 5,000-character member values
- **THEN** each is cut at 200 with its full length stated, and the note counts two cuts and explains how to read more

#### Scenario: A control's own long text
- **WHEN** a TextBox or the Immediate window's editor holds 9,000 characters
- **THEN** its `value` retains 4,000 characters with the full length and dropped end stated: the start for a TextBox, the end for the Immediate window

#### Scenario: An output document member
- **WHEN** the Immediate window holds 9,000 characters
- **THEN** its owner's `Document` member retains the last 200, states that the first 8,800 were cut, and explains how to read more

### Requirement: Inspection SHALL give the text of every item a list holds
`inspect_element` on a list, an open dropdown or a tab control SHALL give `items`, the text of each item as `select`
matches it, including items whose rows are scrolled out of view, and SHALL leave the list where it was. It SHALL
leave out items that do not show, and list at most 200, with `itemsNote` saying what was left out. For a dropdown
that is closed it SHALL give no `items`, and `itemsNote` SHALL say to expand it; it SHALL NOT open it.

#### Scenario: Options' Language dropdown
- **WHEN** the Language dropdown, which holds more items than it makes rows for, is expanded and inspected
- **THEN** `items` gives the text of every item, and `select` takes any of them as written

### Requirement: The Immediate window's editor SHALL be found by match and read where it is shown
`dump_visual_tree`'s `match` SHALL find the Immediate window's editor by its class, `TextEditor`, and by the window's
name, under a path that is the same in every language. `inspect_element` on that editor SHALL report the window's text
as its `value`, with `isReadOnly`. An editor whose document is a project file SHALL leave its text to `get_file_content`.

#### Scenario: Reading a program's Debug.Print output
- **WHEN** the Immediate window holds a run's output and `dump_visual_tree` is called with `match: "TextEditor"`
- **THEN** the Immediate window's editor is among the matches, and `inspect_element` on it gives the output as `value`

#### Scenario: A code window's editor
- **WHEN** a code window's editor is inspected
- **THEN** its `value` is absent, and its file is read with `get_file_content`

### Requirement: Inspection SHALL report the mouse pointer a control shows
`inspect_element` SHALL give `pointer` for a control showing a pointer set on it or above it: a running program's
MousePointer by number and name, the pointer drawn, where it is set, and `setBy`, which says whether it is the
control's own value, one set over it as `Screen.MousePointer` sets it, or a style's. A pointer the runtime did not make
SHALL be reported as not recorded, never guessed, and a control with none set SHALL have no `pointer`.

#### Scenario: Screen.MousePointer over a control's own
- **WHEN** a running form's code sets `Screen.MousePointer = 11` over a button whose own MousePointer is 2
- **THEN** the button's `pointer` is 11, Hourglass, set by Override, and after `Screen.MousePointer = 0` it is 2, Cross, its own

### Requirement: Inspection SHALL report what a tree has selected
`inspect_element` on a tree SHALL report in `selectionItems` the rows the tree has selected, each named as its row
reads, and SHALL report an empty list only when nothing is selected. A tree whose peer offers no selection provider
SHALL be read from the tree itself. `inspect_element` on a node with the `selectionItem` provider SHALL report in
`isSelected` whether its own list has it selected, and SHALL leave that field out on a node without the provider.

#### Scenario: A row reads as selected or not
- **WHEN** one row of a list is selected and each row is inspected
- **THEN** `isSelected` is true on that row, false on the other, and absent on the list

#### Scenario: A selected watch row
- **WHEN** a Watches row is selected and the Watches tree is inspected
- **THEN** `selectionItems` names that row

#### Scenario: A cleared tree
- **WHEN** the row is removed from the selection and the tree is inspected again
- **THEN** `selectionItems` is empty

### Requirement: Interrupted keyboard typing SHALL distinguish sending a key from applying its edit
When a key sent by keyboard `type_text` opens a dialog, the reply SHALL identify that key's position
and target, describe the dialog and where it opened, warn that the key may not have landed, and state
that no later keys were sent. It SHALL tell the caller to answer the dialog and check the text before
deciding what to send next.

#### Scenario: A key opens the reset prompt
- **WHEN** the first key of `xyz` opens a dialog
- **THEN** the reply identifies key 1 of 3 as sent and possibly unapplied
- **AND** it directs the caller to answer and check the text rather than blindly send `yz`

### Requirement: Shutdown SHALL preserve the reply and a cancelled IDE's server
`shutdown_ide` SHALL close the main window only after its HTTP response completes. Server cancellation
and context disposal SHALL wait for desktop exit, so a refused or cancelled close leaves automation
available. The reply reports a request, not confirmation of process exit.

#### Scenario: Shutdown reports unsaved work before closing
- **WHEN** `shutdown_ide` is called
- **THEN** it captures the save prompt's unsaved project, form, module and carried-file state on the UI thread, after applying open editor buffers
- **AND** with `force: true` the reply lists `discardedDocuments` as project/document names (a project's settings use the project name), including an empty list when none were modified, and says the changes were discarded
- **AND** with `force: false` and unsaved work the note names the documents and says a save-changes prompt will open and wait, directing the caller to `dump_visual_tree {window: "auto"}` then `interact` on Yes, No or Cancel; Cancel keeps the IDE running
- **AND** with `force: false` and no unsaved work the note continues to direct the caller to poll `/health` for exit

#### Scenario: Unforced shutdown during a hosted run
- **WHEN** `shutdown_ide` is called with `force: false` during a run the IDE hosts
- **THEN** the run ends before the reply and before any save prompt, and `projectStopped` is true

#### Scenario: Unforced shutdown during an external debug session
- **WHEN** `shutdown_ide` is called with `force: false` with an external debug session active
- **THEN** `projectStopped` is false and the note explains that the session stops when the close goes ahead and survives a Cancel

#### Scenario: Shutdown is requested through a tool call
- **WHEN** `shutdown_ide` returns its result
- **THEN** the main-window close is deferred until the HTTP response completes

#### Scenario: A close is cancelled
- **WHEN** shutdown is requested but the IDE stays open
- **THEN** the automation server and its context remain available

### Requirement: The embedded host SHALL leave process signals to the IDE
The embedded web host SHALL use a lifetime that installs no process signal handlers. On Unix, a Debug
IDE started with `--server-port` SHALL handle SIGTERM by dispatching the forced `shutdown_ide` cleanup
and main-window close to the UI thread. Its signal registration SHALL be disposed at desktop exit.

#### Scenario: A supervisor terminates an automation IDE
- **WHEN** the IDE receives SIGTERM on Unix
- **THEN** it stops the running project and closes remaining dialogs before closing the main window
- **AND** the web host does not independently stop and leave a live IDE without automation

### Requirement: Server startup failure SHALL preserve forced-exit cleanup order
On server startup failure, the IDE SHALL dispose the add-in loader before forcing desktop shutdown,
so closing an unanswered consent dialog cannot persist a decision. It SHALL attempt shutdown with the
reported exit code even if cleanup throws, and SHALL close the log after shutdown returns so window
closing messages can still reach the file.

#### Scenario: The requested port is already taken
- **WHEN** the server cannot bind the requested port
- **THEN** the add-in loader is disposed before desktop shutdown runs with exit code 3
- **AND** a cleanup exception does not prevent that shutdown
- **AND** the log closes after desktop shutdown returns

### Requirement: The server SHALL be inactive unless explicitly requested
The IDE SHALL start no server, open no port and create no listener unless a port is supplied at launch.

The IDE's normal job does not involve accepting connections, and a port that opens because the application
started is a port nobody decided to open. Requiring it to be asked for means the default posture costs
nothing and exposes nothing, and the presence of a listener is always attributable to a deliberate act.

#### Scenario: Starting the IDE normally
- **WHEN** the IDE is launched without a port
- **THEN** no server starts and nothing listens

#### Scenario: Starting with automation enabled
- **WHEN** the IDE is launched with a port
- **THEN** the server starts on it and the chosen port is recorded in the log so tooling can find it

### Requirement: The server SHALL be absent from distributed builds
The server and its supporting dependencies SHALL be excluded from release builds, so that a distributed
binary cannot serve automation requests under any argument.

Being off by default protects a user who does nothing; being absent protects one who is talked into
something. It also keeps a web-server dependency out of shipped binaries, which is worth having for its own
sake — the smallest attack surface is the code that is not there.

#### Scenario: CI checks the distributed configuration
- **WHEN** the build-ide job runs
- **THEN** Desktop and Standalone compile in Release
- **AND** the Desktop output is checked for server code, MCP dependencies and AspNetCore references

#### Scenario: A released build asked to serve
- **WHEN** a distributed build is launched with a port argument
- **THEN** the argument has no effect and nothing listens

### Requirement: The server SHALL report readiness separately from serving automation
The server SHALL offer a health check that succeeds once the process is running, distinct from the
automation endpoint.

Automation tooling needs to know when the IDE has finished starting before it sends anything, and the
alternative — retrying a real request until it stops failing — cannot distinguish "not ready yet" from
"broken". A dedicated check makes the wait loop trivial and unambiguous.

#### Scenario: Waiting for the IDE to be ready
- **WHEN** tooling polls the health check after launching the IDE
- **THEN** it succeeds once the IDE is running, and automation calls can begin

### Requirement: The tool surface SHALL cover inspection, navigation, editing and execution
The server SHALL expose tools to inspect project and editor state, open and activate documents, read
diagnostics, manipulate the form designer, control execution and debugging, and observe and drive the
interface itself.

The purpose is to let an agent do what a developer sitting at the IDE could do. A surface that only reads
proves rendering but cannot set up the state worth looking at; one that only writes cannot check its own
work. Both halves are needed for the loop to close without a human in it.

#### Scenario: Verifying a change to a visual surface
- **WHEN** an agent needs to confirm a change to the interface
- **THEN** it can set up the required state, act on the interface, and observe the result without human help

### Requirement: Interface automation SHALL be generic rather than per-surface
The server SHALL provide a general means of discovering a control, acting on it, and inspecting the result,
sufficient to reach interface surfaces without a purpose-built tool for each one.

The alternative is a tool per interaction, and that surface grows without limit — every dialog and panel
eventually gets its own verb, the list stops fitting in an agent's context, and each addition is a small
maintenance burden forever. A generic discover-act-inspect trio means new interface work is automatable the
day it lands, with nothing to add.

#### Scenario: Driving a newly added dialog
- **WHEN** a dialog is added to the IDE
- **THEN** an agent can find its controls, act on them and check the outcome, with no new tool

#### Scenario: Selecting a property hidden by a collapsed category
- **WHEN** `interact` selects a property by text in the categorized Properties list or by its row path and its category is collapsed
- **AND** the category row and its toggle are showing
- **THEN** the refusal SHALL name the category as displayed and tell the caller to `toggle` the Button in that row
- **AND** the selection and category expansion remain unchanged

#### Scenario: A hidden control has showing copies
- **WHEN** `interact` refuses a provider or pointer action on a hidden control
- **AND** the same window contains showing controls of the same type with the same label or non-empty automation ID
- **THEN** the refusal SHALL give the showing copy's addressable path when there is one, or the total count and first three paths when there are several
- **AND** no action is performed; the caller chooses which path to target
- **AND** when no copy shows, the existing guidance to make the control show remains

#### Scenario: A grid recycles a row after filtering
- **WHEN** filtering a DataGrid leaves recycled rows in its rows presenter
- **THEN** interface discovery SHALL omit those rows and their stale cells
- **AND** the remaining current rows SHALL each appear once with paths that resolve to them

### Requirement: Icon-only controls SHALL expose localized action names
The IDE SHALL give the dock pane's Menu, Pin, Maximize/Restore and Close buttons and tab scroll arrows
localized automation names describing their actions. The name SHALL belong to the control's automation peer and be
accepted by path matching, as well as being available to screen readers. Document-tab close buttons, designer caption buttons,
dropdown toggles, property color/font picker buttons and all eight scroll bar line/page buttons SHALL likewise
have localized names describing their actions. Menu scroll arrows and ButtonSpinner increase/decrease
buttons SHALL also expose localized action names. Dialog descriptions SHALL list only visible answer buttons,
excluding toggle buttons, repeat buttons and buttons owned by another control’s template.

#### Scenario: Discovering an icon-only dock button
- **WHEN** a caller discovers a dock pane's close button
- **THEN** its name describes closing the pane in the active language, rather than naming the glyph's .NET type

#### Scenario: Discovering scroll bar buttons after a language change
- **WHEN** a caller inspects a vertical or horizontal scroll bar after changing the IDE language
- **THEN** its line and page buttons expose action names in the active language, including on existing controls
- **AND** path matching accepts those names

### Requirement: A purpose-built tool SHALL be justified against the generic mechanism
A new dedicated tool SHALL be added only where the generic mechanism genuinely cannot reach the surface, and
where the tool reads state the interface does not expose, performs a transaction such as persisting or
recording an undoable step, or is materially more reliable than addressing a control by path.

Without a stated bar, "add a tool" is always the easiest answer and the surface sprawls by default. With
one, the question has a decidable answer — and the three exceptions are real: some state exists only in a
model with no visual representation, some actions must be atomic, and addressing a control by its position
in a tree is fragile in a way a direct call is not.

#### Scenario: Proposing a new tool
- **WHEN** a new tool is proposed
- **THEN** it is accepted only if the generic mechanism cannot reach the surface and one of the exceptions applies

#### Scenario: A tool that duplicates the generic mechanism
- **WHEN** a proposed tool does something the generic mechanism already does
- **THEN** it is declined in favour of the generic mechanism

### Requirement: A reply field SHALL explain itself where it appears
A reply field that needs explaining SHALL carry its explanation in the reply, beside the field, when the field
appears. A tool's description SHALL name the field and the vocabulary it uses, and SHALL keep to what a caller needs
before the first call. A tool description SHALL stay within 1900 characters, so that a merge adding both sides' text
cannot take it past the 2048 a client delivers (#638, #2511).

#### Scenario: A new reply field
- **WHEN** a tool's reply gains a field whose meaning is not plain from its name and value
- **THEN** the reply says what it means, and the description names the field without explaining it

#### Scenario: A description past the budget
- **WHEN** a change takes a tool or parameter description past 1900 characters
- **THEN** the build fails, naming the tool, unless the tool is still listed as not yet brought within it

### Requirement: The server SHALL serve only requests that originated on this machine
The server SHALL refuse any request whose `Host` header does not name a loopback address on the port it
bound, and SHALL refuse any request carrying an `Origin` that is not itself loopback on that port. The check
SHALL apply to every endpoint, including the health check. A request with no `Origin` SHALL be served, and a
refusal SHALL be distinguishable from the endpoint not existing.

Binding to loopback is not by itself the control it appears to be. It prevents a request arriving from the
network. It does not prevent a browser already running on this machine, and a browser is the only client that
reaches a local port without anyone choosing to.

The vector is DNS rebinding, and it defeats same-origin protections rather than being caught by them: a page
from another site is same-origin with itself, its name is re-resolved to a loopback address, and the request
arrives with no preflight because as far as the browser can tell nothing changed. The one thing the trick
cannot hide is the `Host` header, which still names the site the browser was asked for.

The absence of an `Origin` is not suspicious and must not be refused, because an automation client is not a
web page and sends none. Refusing it would turn a security control into an outage.

This addresses the browser vector only. Anything that can already open a socket to the port may put whatever
it likes in a header, and the control against that is authentication, which this requirement does not claim.

The IDE and the real-HTTP test server SHALL install the same loopback middleware. Tests SHALL exercise
foreign `Host` and `Origin` headers on `/mcp`, a foreign `Host` on `/health`, and a permitted loopback request.

#### Scenario: A request naming this machine
- **WHEN** a request arrives whose `Host` is a loopback address on the bound port
- **THEN** it is served

#### Scenario: A rebinding attempt
- **WHEN** a request arrives on the loopback interface whose `Host` names some other site
- **THEN** it is refused before reaching any endpoint

#### Scenario: An ordinary automation client
- **WHEN** a request arrives with a loopback `Host` and no `Origin` header
- **THEN** it is served

#### Scenario: A page that reached the right host
- **WHEN** a request arrives with a loopback `Host` but an `Origin` naming another site
- **THEN** it is refused

#### Scenario: The health check
- **WHEN** a request whose `Host` is not loopback asks for the health check
- **THEN** it is refused, rather than being told the project name and language-service state

### Requirement: Direct member writes stay inside the owning project and preserve replaced bytes

`set_file_content`, `set_control_property` and `add_control` SHALL refuse path-shaped document names,
parent traversal, destinations outside the owning project's folder, and linked destinations or ancestors,
before changing code, properties or controls. The folder SHALL be the project file's directory, or its
working directory when the project has no file. An armed first-save destination and any binary companion
SHALL pass the same checks. A destination with no project folder SHALL be refused. Links inside the folder
MAY also be refused conservatively.

Before attempting a replacement, these tools SHALL preserve existing source and companion bytes in
unique, exclusively created, flushed recovery files. A successful reply SHALL name those files and explain
how to restore them, in one sentence that gives file names alone, since the reply gives the folder already.
A save exception SHALL also report available recovery files. Failure to preserve bytes
SHALL refuse the edit. `add_file` SHALL remain model-only until a later Save.

A call that writes nothing SHALL leave no new recovery files, including on refusal or exception, and
SHALL NOT prune previous recovery files. A copy that cannot be removed SHALL be kept, and named in the
reply, rather than fail the call. Successful writes SHALL keep the newest five copies per file.
A refusal after a property was set in the IDE SHALL say that the property is set there while the copy
on disk is unchanged.

#### Scenario: Five refused edits follow a successful write

- **WHEN** a successful direct member write is followed by five calls that write nothing
- **THEN** no new recovery files remain and the successful write's recovery files still exist

#### Scenario: An unsaveable form accepts a property in memory

- **WHEN** `set_control_property` sets a property but the form cannot be saved faithfully
- **THEN** the refusal says the property is set in the IDE and the copy on disk is unchanged
- **AND** no new recovery file remains

#### Scenario: A loaded member points outside its owning project

- **WHEN** a direct member write resolves a loaded document whose path is outside its project folder
- **THEN** the tool refuses, naming the path, without changing the model or the file

#### Scenario: A first-save answer leads outside

- **WHEN** a pathless member has an armed destination outside its project folder
- **THEN** the tool refuses before editing and says the answer is still pending and how to clear it

#### Scenario: Replace existing source and binary resources

- **WHEN** a direct member write saves a document with an existing source and companion
- **THEN** the reply names recovery files holding their previous bytes and explains how to copy them back

### Requirement: A tool that writes a file SHALL report whether it was written
Where a tool asks the IDE to write a file, it SHALL report the outcome the IDE actually reached. A write
the IDE refused SHALL NOT be reported as a success, and the report SHALL say the file on disk is unchanged.

An automation client has no dialog to read. Everything a developer would learn from a warning — that the
file was left alone, and why — reaches an agent only through the tool's own answer, so an answer that says
"written" when nothing was written is not a cosmetic inaccuracy: it is the only signal there was, and it
was wrong. The agent then proceeds on the belief that its change is on disk, and every step after that is
built on it.

This matters most where the IDE is behaving correctly. A refusal is the IDE working as designed, protecting
a file it cannot reproduce; reporting it as success converts a safe outcome into a misleading one at the
surface, which is the one place the protection cannot be seen.

#### Scenario: A write the IDE refuses
- **WHEN** a tool asks the IDE to write a file the IDE will not reproduce
- **THEN** the tool reports that it was not written, and that the copy on disk is unchanged

#### Scenario: A write that succeeds
- **WHEN** a tool asks the IDE to write a file it can reproduce
- **THEN** the tool reports success, as before

### Requirement: The captured conversation SHALL be readable through the automation surface, in two tiers
The server SHALL expose the recorded conversation to an automation client: a filterable listing of message
envelopes, and retrieval of one message's content by its identifier. It SHALL also allow a connection to be
armed and disarmed, and the IDE SHALL accept an argument at launch that arms capture before any connection
is made.

An agent verifying a language feature has the same problem a person does, and a sharper version of it: it
cannot tell "the request was never sent" from "the answer came back empty" from "the answer was fine and the
panel rendered it wrong". Only the last is a user-interface defect. A capture that only a human can read
leaves the loop that does most of the verifying here unable to use it.

The two tiers are not an optimisation. A conversation is measured in megabytes per minute of typing, so a
tool that returned one whole would be unusable; and the split already exists in the record, because
envelopes are retained always and content only when armed. Listing is cheap and answers most questions;
fetching one body answers the rest.

The launch argument exists because the documented development loop restarts the IDE on every iteration,
while arming is deliberately session-scoped. Without it, every iteration would begin by arming again.

#### Scenario: Working out why a feature did nothing
- **WHEN** an agent lists the envelopes for a connection after exercising a feature
- **THEN** it can see whether the request was sent, what came back, and how long it took

#### Scenario: Reading one message
- **WHEN** an agent asks for a specific message's content
- **THEN** it receives that message and not the conversation around it

It SHALL also allow a connection's record to be discarded without disarming it. A loop that exercises one
thing, reads the record and moves on needs the next reading to contain only the next thing; discarding that
also stopped the recording would make every iteration after the first useless.

A listing SHALL say how many entries matched when it returns fewer, for the same reason a truncated message
body states its true length: a list that quietly stops reads exactly like a complete one.

#### Scenario: A development loop that restarts the IDE
- **WHEN** the IDE is launched with capture requested
- **THEN** capture is armed before the first connection is made, including its initialization exchange

#### Scenario: Moving on to the next thing
- **WHEN** a connection's record is discarded
- **THEN** the record is empty, the connection is still armed, and what follows is recorded

#### Scenario: More matched than were asked for
- **WHEN** a listing is limited
- **THEN** the most recent matches are returned, and the total that matched is stated
- **AND** a poll, which asks for what changed after a sequence, returns the earliest changes instead, with a sequence
  to continue from, and keeps requests ended together together even past the limit, saying it was cut short only
  when something matched was left out

### Requirement: Capture state SHALL report configured language servers

`get_lsp_capture_state`, `arm_lsp_capture`, and `clear_lsp_capture` SHALL include `servers` in their capture state.
It SHALL list every registry registration by ordinal `id`, with `displayName`, `extensions`, the `state` enum name,
and the last attempt step's `detail`, or null if there is none. The list SHALL be empty for a client without a
registry. The capture's own `connections` list SHALL continue to report connections after their records are cleared.
An empty note that names a configured server SHALL keep the explanation of a cursor from an earlier run.

#### Scenario: The capture knows no connections and a registration has a detail
- **WHEN** `list_lsp_messages` finds no known capture connections and at least one registration has a last-step detail or has failed
- **THEN** the empty note SHALL say that nothing is recorded and give the state and verbatim detail of every such registration
- **AND** of a failed registration it SHALL say that opening a document does not start it again
- **AND** it SHALL point to `get_lsp_capture_state` for all configured servers

#### Scenario: The requested id belongs to a registration the capture has never seen
- **WHEN** the capture knows connections and the requested `connectionId` is unknown to the capture but matches a registration by ordinal id
- **THEN** the empty note SHALL say the server is configured and has no connection, give its state and last-step detail if present,
  or give the extensions of the documents that start it if the detail is absent and the server has not started
- **AND** of a failed registration it SHALL say that opening a document does not start it again
- **AND** it SHALL point to `get_lsp_capture_state` for all configured servers

### Requirement: The capture SHALL remain present in builds the automation server is absent from
The recording machinery SHALL be part of the shipped application rather than of the automation server, so
that removing the server from a distributed build does not remove the ability to record.

The automation server is a development tool and is compiled out of distributed builds. The inspector is not:
its audience is somebody writing a language server against a HexIDE they downloaded. Placing the recording
beside the tools that read it would tie the shipped feature to the unshipped one, and the failure would show only
in a Release build, which is why CI compiles that configuration and a test guards where the recording lives.

#### Scenario: A distributed build
- **WHEN** a build that excludes the automation server is asked to record a conversation
- **THEN** it records it, and only the automation tools are absent

### Requirement: Routed document saves SHALL report completion within a bounded wait
`invoke_menu_item`, `press_key` and `interact` SHALL await a code-editor save they start, including formatting,
within a two-second budget. The reply SHALL report completion and whether an armed answer was taken or
remains pending because no picker opened. At budget expiry it SHALL report the save still running and any
answer still armed. The save SHALL continue, with errors still reaching the IDE error handler (#4047).

#### Scenario: Formatting delays a pathless document's picker
- **WHEN** a routed Save starts formatting and an armed answer awaits its picker
- **THEN** the reply waits for the save task within the budget before reporting the answer's state

#### Scenario: Formatting exceeds the budget
- **WHEN** formatting remains unfinished when the wait budget expires
- **THEN** the reply says the save is still running and any unused answer is still armed, without claiming
  that no picker will open

### Requirement: An automation client SHALL be able to answer a native file dialog
The server SHALL let a client pre-answer the next file dialog the application opens, with a path or with a
cancellation, and SHALL let armed answers be discarded. An armed answer SHALL be consumed by exactly one
dialog. Nothing about the flow below the dialog SHALL be bypassed, and no file SHALL be created by arming
an answer. The reply that arms an answer SHALL say which dialog will take it: the next one, or, with answers already
armed, its place from now and how many are spent before it (#3913). The facility SHALL be absent from builds the
automation server is absent from.

A file picker is a native operating-system dialog. It is outside the control tree, so the tree cannot see
it and no path addresses it. The server can keep answering while one is open (#2870). Every feature
that ends in Save As, Open, Make EXE, Add File or Export was therefore verifiable only by asking a person
to click, which is the one thing the development loop is not allowed to require.

Single-shot rather than a standing override, because an answer left armed silently redirects the next
unrelated save, and that damage surfaces somewhere other than where it was caused.

#### Scenario: Driving a save
- **WHEN** a client arms a path and then invokes an action that opens a save dialog
- **THEN** the flow proceeds as though a person had chosen that path, and the file is written there

#### Scenario: Driving a cancellation
- **WHEN** a client arms an empty answer and an action opens a file dialog
- **THEN** the flow proceeds as though the dialog had been cancelled

#### Scenario: An answer that was never spent
- **WHEN** a client arms an answer and the expected dialog does not open
- **THEN** the answer remains armed and is reported as such, and discarding it is possible

#### Scenario: Arming behind another answer
- **WHEN** a client arms a form's path and then a project's path for Save Project As
- **THEN** the second reply says the 2nd file dialog to open from now returns the project's path, and that the
  answer armed before it is spent first

#### Scenario: A distributed build
- **WHEN** a build excludes the automation server
- **THEN** it contains no way to bypass a file dialog

### Requirement: An uncovered native picker is reported and blocks further actions
The server SHALL track native file pickers until they complete or fail, recording their title, or that HexIDE gave
none, and suggested file name. `invoke_menu_item`, `interact`, `answer_next_file_dialog`, `clear_file_dialog_answers`
and `dump_visual_tree` SHALL report an open picker.
Menu and control actions SHALL refuse while one is open, leaving armed answers untouched. The note SHALL explain
that the picker is outside the control tree, must be closed or cancelled in the operating system, and cannot be
answered after opening by arming an answer. Clearing answers SHALL NOT close the picker.

#### Scenario: A project save exhausts its armed answers
- **WHEN** a save consumes the last armed answer and opens another native picker
- **THEN** its action reply and subsequent tree and clear replies name the open picker
- **AND** another menu or control action is refused without consuming any newly armed answer

#### Scenario: Arming under an open picker
- **WHEN** a client arms an answer while a native picker no answer covered is open
- **THEN** the answer is armed for a later picker, and the reply names the open picker and says an armed answer
  cannot answer it

#### Scenario: Arming a project save
- **WHEN** a caller reads `answer_next_file_dialog`'s description
- **THEN** it explains one answer per picker, in forms, modules, project and group order as needed
- **AND** it explains that Save As and a scratch project's user save ask for every member and the project even with working-copy paths

### Requirement: One armed answer SHALL be able to name several files, for an Open that allows them
The server SHALL let a client arm one answer that names several files, in order, as a person selects them in an
Open dialog that allows several. Only such a dialog SHALL take all of them. A save dialog, or an Open that takes one
file, SHALL answer it as cancelled rather than with its first file, which no person could have chosen there, and
a reply SHALL say so: the reply of the save, `interact`, `invoke_menu_item` or `press_key` call whose action opened
the dialog, or else the next reply that arms or discards an answer.

#### Scenario: Adding two files at once
- **WHEN** a client arms two module paths as one answer and invokes Add File
- **THEN** both modules join the project

#### Scenario: Several files reach a save
- **WHEN** a client arms two paths as one answer and a document without a file is saved
- **THEN** nothing is written, and the save's reply fails, saying its picker answered as cancelled and why

#### Scenario: A refused answer reaches a dialog an action opened
- **WHEN** a client arms a path that isn't a folder and invokes a button that opens a folder picker
- **THEN** the folder picker answers as cancelled, and that invoke's reply says why, once

### Requirement: open_file SHALL put the caret at a line and column in the editor it opens
Given a line, and a column if wanted, `open_file` SHALL put the caret there in the editor it opens, a code window's or
a carried file's, numbering both from 1 as the editor does, against the text `get_file_content` returns. A place off
the text SHALL be refused before anything opens. A fold over the caret SHALL be opened, and the note SHALL read the
caret's line, column and offset back from the editor. Without `line`, the note SHALL still read the caret back,
without requesting a new position, both when opening a new window and activating an existing one. In a split code
window the caret, keyboard focus and the note SHALL all be those of the pane that last had focus.

#### Scenario: A split code window
- **WHEN** the lower pane of a split code window last had focus and `open_file` names a line in that window
- **THEN** the lower pane moves and has keyboard focus, the top pane keeps its caret, and the note gives the lower pane's
  line and column with no claim that the caret went elsewhere

#### Scenario: A carried file
- **WHEN** `open_file` opens a carried file at line 3, column 5
- **THEN** its editor's caret is there, and the note says so

#### Scenario: A place off the text
- **WHEN** `open_file` names a line past the file's last
- **THEN** nothing opens, and the reply gives the lines it has

### Requirement: open_file SHALL say when its caret is where type_text would be refused
When the caret after `open_file`, with or without `line`, is in a part of a code window only the IDE changes, a form's
header or a member's Attribute lines, the note SHALL name that part and give the nearest place that can be edited by line, column and offset.
When the whole window refuses typing, the note SHALL say so. A caret where `type_text` writes SHALL add nothing.

#### Scenario: A line inside a form's header
- **WHEN** `open_file` opens Form1 of a new project at line 16, inside its header
- **THEN** the note says the caret is in the document's header (its designer block, class header or leading Attribute lines),
  which only the IDE changes, and names line 18, column 1,
  offset 485, as the nearest place that can be edited

### Requirement: A tool that names a document SHALL name its project, and count lines from the top of the file
A tool that accepts or reports a form, module or class SHALL identify it by its project and its name, SHALL
find it in any loaded project, and SHALL match both without regard to case. Where a reply also carries the name
a language server knows the document by, it SHALL say so. Every line number a tool accepts or reports SHALL be
counted from the top of the file, header included. Reading a document's content SHALL return its whole file
whether or not it is open. Writing content SHALL NOT be refused for being in the shape reading returned — the
whole file with its header unchanged, or the code alone — which leaves the existing refusal of a document the
IDE will not save in force for its own reason. A refused whole replacement SHALL report a changed header first,
then each member whose Attribute lines are changed, added or removed, in the same reply. For a form whose header isn't one
VB6 writes, as an add-in's own format gives it, only the whole file with that header unchanged SHALL be accepted, since the
code alone can't be told from a changed header there.

A caller that has never seen the IDE cannot know which of a document's several names a bare `uri` field holds,
and a name that is only unique within a project is ambiguous the moment a group is open. A read whose result
the matching write refuses breaks the most basic loop an automation client runs.

Run-control pause notes SHALL qualify the module with the running project. Locals and watch replies SHALL
identify the running project in which expressions are evaluated. Active-designer replies SHALL name the
designer's document, including a UserControl's or PropertyPage's owning module. Tab listings SHALL report
project and document for source editors and designers. Tab activation and closing SHALL accept a document
name with an optional project through the document lookup, alongside title addressing for tool tabs. A match
that names more than one tab SHALL be refused; a caller MAY select code or designer by tab type.

#### Scenario: Choosing between code and designer tabs
- **WHEN** both tabs for Second/Form1 are open and a caller addresses Form1 in Second without a tab type
- **THEN** the call refuses the ambiguity and explains how to select code or designer
- **WHEN** the caller also supplies the designer type
- **THEN** only Second/Form1's designer is activated or closed, and the reply names Second and Form1

#### Scenario: Setting a breakpoint by name in the wrong case
- **WHEN** a client sets a breakpoint in `form1` of a project containing `Form1`
- **THEN** it is shown in `Form1`'s gutter, pushed to the next run, and saved with the project

#### Scenario: Reading and writing back a form
- **WHEN** a client reads the content of a form the IDE will save, and writes the same text back
- **THEN** the write succeeds and the form is unchanged, but for a member's attribute line naming another name than
  its member's, which the save writes with its member's name, as the form's own Save does

#### Scenario: Writing an add-in's form with its design changed
- **WHEN** a client submits the file of a form in an add-in's own format, with its design changed
- **THEN** the write is refused without changing the document, and the reply asks for the whole file with its header as it was read

#### Scenario: A replacement changes both the header and a member's Attribute lines
- **WHEN** a client submits a whole file with both its header and a member's Attribute lines changed
- **THEN** the write is refused without changing the document, and the one reply names the header first and the member next

### Requirement: Automation saves explain rewritten member qualifiers
The successful replies from `set_file_content`, `set_control_property` and `add_control` SHALL report in their
`note` any member Attribute qualifiers their save rewrote, naming the old and new names and explaining that
VB6's own Save writes the member's name.

#### Scenario: A save rewrites a stale qualifier
- **WHEN** any of those tools saves a document with `Attribute Gone.VB_Description` under `Public Function Total()`
- **THEN** its successful reply explains that the save wrote Total's Attribute lines with its name, where they said Gone

### Requirement: An IDE started for an agent session SHALL run tool calls from that session only
When the IDE is started with the name of an agent session, the server SHALL run a tool call only when the client names
that same session. It SHALL answer any other tool call, from a client naming another session or none, with an error
that names the session the IDE serves and identifies its process, and SHALL NOT run it. An IDE started without a
session SHALL serve a client that names no session, and SHALL refuse a client that names one in the same way.

#### Scenario: The session the IDE serves
- **WHEN** a client naming the session the IDE was started for calls a tool
- **THEN** the tool runs and its reply is returned

#### Scenario: Another session's client
- **WHEN** a client naming a different session, or none, calls a tool on an IDE started for a session
- **THEN** the call is answered with an error naming the IDE's session and process, and the tool does not run

#### Scenario: An IDE started without a session
- **WHEN** a client naming no session calls a tool on an IDE started without a session
- **THEN** the tool runs, as it would for a single developer with nothing configured

#### Scenario: A named session reaches an IDE started without one
- **WHEN** a client naming a session calls a tool on an IDE started without a session
- **THEN** the call is answered with an error saying the IDE serves no session, and the tool does not run

### Requirement: A refused tool call SHALL leave the client connected and told why first
A tool call refused because it came from another session SHALL be answered as an error result rather than as a refused
request, so that the client stays connected and can read the reason however many calls it makes. The refusal SHALL be
given before any other check on the call, such as of its arguments, and requests other than tool calls, such as
listing the tools, SHALL be served.

#### Scenario: Repeated calls from the wrong session
- **WHEN** a client naming another session makes several tool calls in a row
- **THEN** each is answered with the refusal, and the client can still list the tools

#### Scenario: A wrong session with wrong arguments
- **WHEN** a client naming another session calls a tool with arguments the tool would refuse
- **THEN** the reply is the session refusal, not a description of the arguments

### Requirement: The health check SHALL name the session the IDE serves
The health check SHALL report the agent session the IDE was started for, beside the process ID it already reports, and
SHALL report none for an IDE started without one.

#### Scenario: Readiness names the session
- **WHEN** tooling polls the health check of an IDE started for a session
- **THEN** the reply names that session beside the process ID

### Requirement: Native window frames are observable

Window inspection SHALL report `nativeStyle` and `nativeExStyle` as unsigned 32-bit masks read from the
Windows HWND, or a `nativeStyleNote` explaining why they cannot be read. These SHALL remain distinct from
the Avalonia frame properties. Other controls SHALL have no frame section.

#### Scenario: Inspecting a running form's window

- **WHEN** a caller inspects the `Window` of a running form on Windows
- **THEN** `nativeStyle` and `nativeExStyle` equal the window's `GWL_STYLE` and `GWL_EXSTYLE`

### Requirement: Window ownership is observable

Window inspection SHALL report `frame.owner` from Avalonia's `Window.Owner` as `{ name, title }`, or
null when there is none. The name SHALL be the value the `window` parameter resolves to that window:
`ide` for the main window, else the running form's name or the window's title, with `#n` when several
visible windows answer to it.

#### Scenario: A window is shown with an owner

- **WHEN** a window shown with an owner is inspected
- **THEN** `frame.owner` names that owner and gives its current title

#### Scenario: The owner is one of two instances of a form

- **WHEN** two visible windows answer to one name and the second owns the inspected window
- **THEN** `frame.owner.name` is that name with `#2`, which the `window` parameter resolves to the owner

#### Scenario: An unowned window is inspected

- **WHEN** a window with no Avalonia owner is inspected
- **THEN** `frame.owner` is null

### Requirement: Native window ownership is observable

On a Windows HWND inspection SHALL report `frame.nativeOwner` from `GetWindow(hwnd, GW_OWNER)`, using
the same identity as `owner` for a known window, or the title and `className` with no `name` otherwise, and null
when there is no native owner. Without a Windows HWND it SHALL omit `nativeOwner`. The two owners can
differ; Windows stacking and minimization follow the native owner.

#### Scenario: A native owner is outside the managed windows

- **WHEN** an inspected HWND's owner is not a known Avalonia window
- **THEN** `frame.nativeOwner` gives its native class name as `className` and its title as `title`, with no `name`

### Requirement: A frame snapshot SHALL show the window whatever covers it

The snapshot tool SHALL accept optional `includeFrame`, default false. When true on Windows, it SHALL
capture the window as Windows renders it, frame included, even where another window covers it, draw its
open popups over it, and report client-origin offsets in image pixels. Where Windows renders nothing, it SHALL
copy the frame rectangle from the screen instead and say how much of it other windows cover. Unavailable
captures SHALL return an actionable error without a client-only fallback.

#### Scenario: Capturing a running form with its caption

- **WHEN** a caller requests `includeFrame: true` for a visible Windows form fully on screen
- **THEN** the PNG includes the frame and the reply reports the client origin within it
- **AND** the same offsets and scale map inspected bounds into the full and inline images

#### Scenario: Another window covers the form

- **WHEN** another application's window covers a running form and a caller requests `includeFrame: true`
- **THEN** the PNG shows the form and its frame, not the covering window

#### Scenario: The host cannot capture the frame

- **WHEN** the window has no Windows HWND, or is hidden or minimized
- **THEN** frame capture returns an error explaining the limitation and what to do next

#### Scenario: A mirrored window

- **WHEN** a caller requests `includeFrame: true` for a window with `WS_EX_LAYOUTRTL`, which Windows draws reversed when asked
  for its pixels
- **THEN** the image is flipped back to show the window as the screen does, the reply says the window is mirrored, and the
  client origin is the client area's left edge on screen

### Requirement: The status bar SHALL show that the automation server is listening
While the automation server is listening, the main window's status bar SHALL show a section naming its port, followed
by the session when the IDE was started for one, as `MCP :5140 · docs-pass`, and SHALL NOT show it before the port is
bound. The section SHALL carry that text as its automation name, its strings SHALL be localised, and a build without the
server SHALL contain no such section.

#### Scenario: Telling sessions' IDEs apart
- **WHEN** an IDE is started with `--server-port 5140 --session docs-pass`
- **THEN** its status bar reads `MCP :5140 · docs-pass`, and one started without `--session` reads `MCP :5140`

### Requirement: The status bar's automation section SHALL say what is driving the IDE
Hovering over the section SHALL show the endpoint, whom it serves, the process ID and the build directory with the user's
profile replaced, that the server answers this machine only with no authentication, the running call if any, the last
call and its time, and the count of calls refused from other sessions with the session the last one named. A dot before
the text SHALL be filled with the theme's highlight while a call runs, and SHALL stay filled across a burst of calls.

#### Scenario: A call from another session
- **WHEN** a call from another session is refused
- **THEN** hovering over the section counts it and names the session it named, and it is not shown as the last call

### Requirement: A snapshot SHALL NOT present a minimized window's last frame as current
The default capture SHALL refuse a minimized window, as the frame capture does, naming the window and how to restore
it with `set_window_state`, and SHALL capture nothing in its place.

#### Scenario: A form minimized after its Resize changed its label
- **WHEN** a running form is minimized with `set_window_state` and `take_snapshot` is asked for it
- **THEN** it is refused, naming the form and the `set_window_state` call that restores it, and no image is written

### Requirement: Snapshots identify the title and capture area

The snapshot description and reply SHALL explain that the image captures the window's client area,
without its title bar or frame unless `includeFrame` asks for them, with open popups included unless the
reply's note says otherwise.
The reply SHALL report the captured window's actual title in `title`, including for the IDE's own
window and an empty caption. It SHALL retain `activeDialog` with its previous meaning for compatibility.

#### Scenario: Confirming a running form's caption

- **WHEN** a caller captures a running form titled Hello
- **THEN** the reply reports `title: "Hello"`
- **AND** `captureArea` explains that the image omits the title bar and frame
- **AND** the compatibility field `activeDialog` still reports Hello

### Requirement: Window mutations await platform confirmation
`set_window_state` SHALL wait at most one second per phase for the requested state and for requested geometry
notifications, return observed window values, and report an unconfirmed request with `success: false` and a
note directing the caller to `get_window_state`. On an X11 display whose root window has no
`_NET_SUPPORTING_WM_CHECK`, an unconfirmed Minimized or Maximized SHALL instead say that no window manager is
running, so nothing will apply it, and that Normal with a position and size still works. Geometry SHALL follow a
confirmed restore, and off-screen validation SHALL precede any mutation. Omitted coordinates SHALL retain the
restored position.

#### Scenario: A window manager applies changes asynchronously
- **WHEN** the platform confirms a state or geometry change after a dispatcher layout pass
- **THEN** the reply waits for confirmation within the bound and reports observed values

#### Scenario: No window manager applies the request
- **WHEN** the requested state remains unconfirmed at the deadline
- **THEN** the reply reports failure, the observed window, and how to re-read its state

#### Scenario: An X11 display with no window manager
- **WHEN** a Minimized or Maximized request goes unconfirmed on an X11 display with no window manager
- **THEN** the reply says no window manager is running, so nothing will apply it, and does not direct the caller to re-read

### Requirement: Window layout follows the allowed client size
Before assigning layout dimensions, `set_window_state` SHALL clamp requested client dimensions to
the working area of the screen at the requested position, allowing for the window frame. After a
confirmed resize it SHALL reconcile any further native adjustment with the actual client size before
replying. When a requested dimension differs from the resulting size by more than one device pixel,
its note SHALL report the requested and allowed sizes in the reply's `0.#` format and explain that
x/y/width/height cannot exceed the screen's working area, without refusing the change.

#### Scenario: The platform clamps an oversized request
- **WHEN** the platform returns a smaller client size than requested
- **THEN** layout never sees the oversized dimensions, and the root and each stacked bottom-docked pane are arranged inside the reported client size
- **AND** the note explains the size change and a later user resize still controls layout

#### Scenario: A fitting size rounds to a device pixel
- **WHEN** a fitting requested size rounds by at most one device pixel at the window's scale
- **THEN** the reply carries no size-change note

### Requirement: The window-state tools SHALL reach any window
`get_window_state` and `set_window_state` SHALL take an optional `window`, resolved as the tree tools resolve it, and
SHALL act on the IDE's own window when it is omitted. The reply SHALL name the window by what reaches it again, and an
unknown name's refusal SHALL say that the IDE's window is the default here.

#### Scenario: No window named
- **WHEN** `get_window_state` is called with no `window`
- **THEN** it reports the IDE's own window, named `ide`

### Requirement: A window name SHALL reach a window a caller can use
A `window` named by a title or a running form's name SHALL reach the one visible window of that name. Where several
share it and sit on one another, each owning the next, the name SHALL reach the one on top, the one a person can use,
and a path that fails there SHALL say that the name reached the window on top of another of that name. Where several
share it side by side, the refusal SHALL list each window's indexed address and title, explain that each address
reaches that window, and retain the explanation of what `auto` reaches.
When no window matches a value exactly, a trailing `#n` with a positive integer SHALL select the n-th visible
window answering to the preceding name, in opening order starting at 1. Hidden windows SHALL NOT count.
An index past the count SHALL be refused with the count. Exact titles, form names and floating-tool keys
containing `#` SHALL keep their existing meaning.

#### Scenario: A dialog and its own message box share a title
- **WHEN** the Find dialog has raised a message box also titled "Find", and a tool is called with `window: "Find"`
- **THEN** it reaches the message box
- **AND** once the box closes, the same name reaches the Find dialog

#### Scenario: Two instances of one form are open
- **WHEN** two instances of Form1 are showing side by side, and a tool is called with `window: "Form1"`
- **THEN** it is refused, listing `Form1#1` and `Form1#2` with their titles and saying each address reaches that window
- **AND** the refusal says which of them `auto` reaches

#### Scenario: An indexed window address
- **WHEN** two visible instances answer to Form1 and no window matches the exact value `Form1#2`
- **THEN** `window: "Form1#2"` reaches the second instance in opening order
- **AND** `window: "Form1#3"` is refused, saying two windows answer to Form1

#### Scenario: An exact title includes an index
- **WHEN** a window is titled "Form1#2" while two other windows answer to Form1
- **THEN** `window: "Form1#2"` reaches the window with that exact title

### Requirement: Floating tools SHALL remain part of the IDE
Automatic window selection SHALL exclude the IDE's Dock host windows, while explicit window titles and
unknown-name listings SHALL still reach and enumerate them. Forced shutdown SHALL leave those hosts open
for the main window's shutdown rather than first closing them as dialogs. A failed path in the IDE SHALL
name any floating tool windows and explain how to dump them for fresh paths.

#### Scenario: A tool floats beside the IDE or a running form
- **WHEN** Immediate is floating and a caller uses `window: "auto"`
- **THEN** selection prefers a real dialog, otherwise a running form, otherwise the IDE
- **AND** `window: "Immediate"` still reaches the floating tool

#### Scenario: A saved IDE path targets a tool that has since floated
- **WHEN** the path fails in the IDE and a tool is floating
- **THEN** the refusal names the floating window title to pass as `window` to `dump_visual_tree`

### Requirement: The window-state reply SHALL say what its numbers measure
The window-state reply SHALL give `scale`, and the window's `outer` rectangle, its `frame` as drawn and its `client`
area, each on the screen in device-independent pixels, beside `x`, `y`, `width` and `height`, which it SHALL keep as
`set_window_state` takes them. Every reply SHALL carry `units`, which says the unit of each and which edge each
measures. A window that is hidden or minimized SHALL have no rectangles, and `outer` and `frame` SHALL be left out
where the platform reports no frame.

#### Scenario: A form moved to 720, 360 screen pixels at 150%
- **WHEN** `set_window_state` moves `window: "Form1"` to `x` 720, `y` 360 on a 150% display
- **THEN** the reply's `outer` starts at 480, 240 and its `frame` and `client` inside it, with `scale` 1.5

### Requirement: Native Wayland's window state SHALL not report a position it doesn't have
On native Wayland `get_window_state` SHALL leave out `x`, `y`, `outer`, `frame` and `client`, and its `note` SHALL say why.
`set_window_state` SHALL refuse `x` and `y` before anything changes, with that reason, and SHALL still apply `state`, `width` and
`height` passed without them.

#### Scenario: Moving a window on native Wayland
- **WHEN** `set_window_state` is given `state` Normal with `x`, `y`, `width` and `height` under `--platform wayland`
- **THEN** it is refused at once, the window is unchanged and the reply says only the compositor can place a window
- **AND** the same call without `x` and `y` succeeds with the new size

### Requirement: Pointer input and window-relative numbers SHALL share the window's coordinates
Where a platform's decorations are drawn in the window's own surface, `interact`, `hover`, `inspect_element`'s `boundingRect` and
`take_snapshot` SHALL all use the window's own coordinates, with its first row at 0, so a click lands on the control it names and a
capture shows the whole window. A popup whose place the platform does not report SHALL be left out of a capture with the reason, and
a control in it SHALL have no `boundingRect`, rather than a position that reads as measured.

#### Scenario: Clicking in a window with client-side decorations
- **WHEN** `interact` clicks a button in a window set in from its surface by a title bar and shadow
- **THEN** the button is pressed, and its `boundingRect` is where `take_snapshot` shows it

#### Scenario: Popup geometry on native Wayland
- **WHEN** a menu or tooltip is open and placed by the compositor under `--platform wayland` with Avalonia 12.1.5 or later
- **THEN** `take_snapshot` includes the popup at its reported position, `inspect_element` reports `boundingRect` inside it,
  and `hover` reports the open tooltip's `tipBounds` in the selected window's coordinates

#### Scenario: A native Wayland popup has not been placed yet
- **WHEN** an open popup's platform position is still default on native Wayland
- **THEN** `inspect_element` SHALL omit its `boundingRect` and `take_snapshot` SHALL leave it out of the image,
  each explaining that the compositor has not placed it yet and asking the caller to retry
- **AND** `hover` SHALL wait up to 500 ms for the tooltip popup's first position change before reading its bounds;
  if it remains unplaced, it SHALL omit `tipBounds` and explain that its position is unknown and hovering again reads it

### Requirement: A DPI-unaware IDE's window state SHALL say why its scale is 1
An IDE started with `--dpi-unaware` SHALL give every window-state rectangle in the pixels Windows reports to it, the
frame included, and its window-state reply SHALL carry a `note` saying why `scale` is 1 on a scaled display.

#### Scenario: The IDE started DPI-unaware on a 150% display
- **WHEN** `set_window_state` gives `window: "ide"` a client area of 860 by 640 in an IDE started with `--dpi-unaware`
- **THEN** the reply's `scale` is 1, its `frame` and `client` lie inside its `outer`, and its `note` says why the scale is 1

### Requirement: Another window SHALL change as a person changes it
`set_window_state` SHALL change a window other than the IDE's own as its minimize, maximize or restore box or its frame
would, so a running form's own events run, and SHALL wait for the program as `interact`'s does. It SHALL refuse what a
person couldn't do, with nothing changed: a state the window has no box for, a size for a fixed border, and any change
to a disabled window or one under a modal dialog.

#### Scenario: Minimizing a running form
- **WHEN** `set_window_state` minimizes `window: "Form1"` and then restores it
- **THEN** exactly one Resize runs for each, with the new state and settled client size, as for its caption buttons
- **AND** Paint follows restoring from minimized, with no Activate, Deactivate, GotFocus or LostFocus
- **AND** the reply names `Form1`

#### Scenario: Maximizing and restoring a running form
- **WHEN** `set_window_state` maximizes `window: "Form1"` and then restores it
- **THEN** each change raises exactly one Resize with the final state and client size
- **AND** Paint follows maximizing, but not restoring from maximized

#### Scenario: Resizing a running form
- **WHEN** a person drags a running form's border or corner with window contents shown while dragging
- **THEN** each move raises one Resize, followed by Paint when the client grows
- **AND** releasing the border raises neither event

#### Scenario: A Fixed Dialog
- **WHEN** `set_window_state` asks a Fixed Dialog form to minimize, or to take a new width
- **THEN** it is refused, naming the missing minimize box or the fixed border, and a move alone is applied

#### Scenario: A form under a MsgBox
- **WHEN** the program's MsgBox is open over its form, and `set_window_state` asks to minimize the form
- **THEN** it is refused, naming the MsgBox, and the form is unchanged

### Requirement: An open popup a control owns SHALL be in the dump and the snapshot
An open context menu or flyout SHALL appear under the control that owns it in `dump_visual_tree`, with its items
addressable, and SHALL be drawn in `take_snapshot`, however it is attached: a ContextMenu, a Button's Flyout, a
ContextFlyout, or a flyout attached with `FlyoutBase.SetAttachedFlyout`, to a Button as to any other control.
An attached context menu or flyout SHALL keep its content below a distinct `ContextMenu` or `Flyout` segment
under its owner, without changing paths or sibling indexes in the owner's own subtree. These paths SHALL
resolve for `inspect_element`, `interact` and `press_key`.

#### Scenario: Open a context menu after discovering its owner
- **WHEN** a caller keeps a path into a tree and opens its attached context menu
- **THEN** the saved path still resolves to the same control and the owner's children keep their indexes
- **AND** the menu's items are addressable below its popup segment and can be invoked

#### Scenario: Expand a pointer-placed context menu
- **WHEN** `interact expand` opens a context menu with `Pointer` placement
- **THEN** it SHALL open where a right-click at the owner's centre would, and the reply SHALL say so
- **AND** closing the menu or an exception during opening SHALL restore its placement settings

#### Scenario: A running Toolbar's dropdown
- **WHEN** a running form's Toolbar opens a dropdown's menu, a flyout attached to its button
- **THEN** the dump lists the menu's items under that button, and the snapshot shows the menu

### Requirement: Expanding a context menu SHALL raise Opening
When `interact expand` opens the addressed control's context menu, it SHALL raise `Opening` once before applying
placement overrides or opening the menu. If the handler cancels, the menu SHALL stay closed with its placement
settings intact, and the reply SHALL name `Opening` as the reason. If this build cannot raise `Opening`,
`interact expand` SHALL attempt to open the menu and say the event was skipped in any successful reply.

#### Scenario: Opening fills a context menu
- **WHEN** `interact expand` opens a context menu whose `Opening` handler adds an item
- **THEN** `dump_visual_tree` lists the item under the menu

#### Scenario: Opening cancels a context menu
- **WHEN** a context menu's `Opening` handler cancels `interact expand`
- **THEN** the reply reports that the handler cancelled, and the menu stays closed

### Requirement: invoke_menu_item SHALL reach what a click on the menu reaches
`invoke_menu_item` SHALL raise each submenu's SubmenuOpened along its path before reading that submenu's items, as
opening it does, so a submenu filled then holds its items. It SHALL match an item whose header is a control by its
automation name, or else its text, and SHALL list that name, never a type name, when a segment is missed.

#### Scenario: A submenu nothing has opened yet
- **WHEN** a path runs through a submenu that a SubmenuOpened handler fills, in a session where nothing has opened it
- **THEN** the handler runs, and the path reaches the item it added

#### Scenario: An item with a TextBlock header
- **WHEN** a path names an item whose header is a TextBlock and whose automation name is its text
- **THEN** the item is reached, and a miss in that menu lists it by that name

#### Scenario: A toolchain's menu header contains a slash
- **WHEN** the path cannot be resolved segment by segment and the remainder names a toolchain entry under
  File > Make With, File > Make Uses, Run > Start Once With or Run > F5 Runs
- **THEN** the tool SHALL match the entire remainder as that entry's header, including any leading slash
- **AND** a path that resolves segment by segment SHALL keep that match

### Requirement: invoke_menu_item SHALL reach an add-in's launch or toolchain only by its shown text or its id
An add-in names its launches and toolchains, so `invoke_menu_item` SHALL match one of their entries only by the text the
entry shows or by its id: the add-in's id, `/`, and the launch's title or the toolchain's id. If the text fits more than one
entry, the tool SHALL refuse, start nothing, and list each entry with its id. It SHALL NOT reach one of these entries by its
raw header or by leaving off a trailing ellipsis.

#### Scenario: A path fits two launches
- **WHEN** two launches show the same text and a path names it
- **THEN** the tool refuses and lists each launch's id, and the path with either id in that place starts that launch

### Requirement: A Make from the menu SHALL say what it made, or why it made nothing
When `invoke_menu_item` starts a Make, its reply SHALL wait for Make to end and SHALL name the program and project it
wrote, with their sizes and whether the program wrote over a file. Otherwise it SHALL give why nothing was written, and
whether a message box saying so is open. A Make waiting at a save dialog nothing answered SHALL be reported as that.

#### Scenario: A Make with its answer armed
- **WHEN** `answer_next_file_dialog` arms a program's path and `invoke_menu_item` runs File/Make
- **THEN** the note names that path and its size, and the project written beside it

#### Scenario: No standalone runner
- **WHEN** a Debug build with no published runner runs File/Make
- **THEN** the note says no program was made, names the folder the runner was looked for in, and says a box is open

#### Scenario: The project type builds a library or component
- **WHEN** `invoke_menu_item` runs File/Make for a project whose maker reports that its type builds no program
- **THEN** the note says the project builds a library or component and says a box is open before any output picker

### Requirement: Make's question before replacing an archive SHALL be reported
A Make asking whether to replace the archive already beside the program SHALL be reported by `invoke_menu_item` as
asking, within about a second, naming the archive. An `interact` that answers the question SHALL report what Make then
did, and a No SHALL be reported as declining to replace the archive, not as a cancelled save dialog.

#### Scenario: A second Make to the same path
- **WHEN** a Make is armed with the path an earlier Make wrote, and runs File/Make
- **THEN** the note says Make asks whether to replace the archive, names it, and says that interact answers the box
- **AND** an `interact` answering No says nothing was written because replacing the archive was declined
- **AND** an `interact` answering Yes names the program made over the earlier one

### Requirement: Make's security prompt SHALL be reported while it is open
A Make waiting on the question about code from outside this computer SHALL be reported by `invoke_menu_item` within about
a second, naming up to five of the files and where each came from, and how many there are when there are more. One waiting
on the question about a program folder on another computer SHALL be reported the same way, naming the folder, and so SHALL
one waiting on the question about a program outside its project's folder, naming each file, or on the one about a project
file's compiler switches, giving them, or on the one about files on another computer that the build would open, naming the
first ten (#7806). The reply SHALL say that the decision is the person's, and SHALL NOT
say how to answer it (#7715). A Make refused because another question about code from outside this computer is already
open SHALL say that, and SHALL NOT say the person declined.

#### Scenario: Make With a toolchain whose build may run downloaded code
- **WHEN** `invoke_menu_item` runs File > Make With > VB6 compiler for a project with a downloaded module
- **THEN** the note says no program has been made and a security prompt is open, and names the module as downloaded
- **AND** Make goes on by itself if the person allows it

#### Scenario: A project with a thousand downloaded files
- **WHEN** the same command, `run_project` or a resume waits on the question about them
- **THEN** the reply says there are 1000, names the first five, and says the prompt lists them all

#### Scenario: Make With a program folder on another computer
- **WHEN** `invoke_menu_item` runs File > Make With > VB6 compiler for a project whose `Path32` names a share
- **THEN** the note says a security prompt is open and names the folder, and nothing on that computer is touched

#### Scenario: Make Project Group with a program outside its project's folder
- **WHEN** Make Project Group is built with its default options, and a program would land outside its project's folder
- **THEN** the Make that automation follows says a security prompt is open and names the program's full path
- **AND** once a person allows it, that same Make goes on to be the first project's

### Requirement: hover SHALL report a tip by the text it shows
`hover` SHALL report a tooltip by its text: a string as written, and a tip that is a control by its visible text
blocks in order. A tip with no text to read SHALL be reported as such, never by a type's name, and an open tip whose
text has not appeared yet SHALL be read again until it does or the dwell ends.

#### Scenario: A carried control's box in the designer
- **WHEN** `hover` reaches the designer's box for a carried control, whose tip is a StackPanel of three text blocks
- **THEN** the reply's tip reads as the control's name, its class and the sentence, joined with ` / `

### Requirement: hover SHALL report where an opened tip is
When a tip opens during `hover`, the reply SHALL give its bounds in the window, in the units of `inspect_element`'s
`boundingRect`, and SHALL say how far its top-left is from the point hovered, since the tip closes when the hover ends.

#### Scenario: A toolbar button's tip
- **WHEN** `hover` opens the Add Form button's tip
- **THEN** the reply's `tipBounds` places the tip in the window, and its detail says where that is from the point hovered

### Requirement: Hiding a tool window SHALL close that window alone
`set_tool_window_visible` with `visible: false` SHALL close the named tool window alone, as its tab's close button does,
leaving open any other tool window tabbed in the same dock. Its reply SHALL say what the window is now, and SHALL name
any other tool window that opened or closed with it.

#### Scenario: Two tools tabbed in one dock
- **WHEN** the Toolbox and the Properties window are tabs of one dock and a caller hides Properties
- **THEN** only Properties closes, the Toolbox stays open, and the reply is "Properties is now hidden."

### Requirement: press_key SHALL refuse a disabled control
`press_key` SHALL refuse a target that is not effectively enabled with the refusal `interact` gives a disabled target,
and SHALL NOT raise the key on it by any route. `inspect_element` SHALL
report `isKeyboardFocusable` false for such a control.

#### Scenario: The disabled region combo in Options
- **WHEN** `press_key` presses Down on Options → Language's region combo while it is disabled
- **THEN** the reply is a refusal saying the combo is disabled and nothing was done, and no key reaches it

### Requirement: hover SHALL say what took the tip when input it did not send moved the pointer
When no tip opens during `hover`'s watch and pointer input it did not send reached the window meanwhile, the reply SHALL
say so as the cause: the real mouse, or another hover running at the same time, with where the pointer went and the control
it is over. It SHALL say to move the real mouse off the window, or to hover one control at a time. It SHALL NOT offer either
cause when no such input came, and SHALL NOT count routed pointer events a tool raises on a control, which cannot move a tip.

#### Scenario: The real mouse resting over the window
- **WHEN** the real mouse moves the pointer onto another control during the watch, and no tip opens
- **THEN** the reply names the real mouse, where the pointer went and what it is over, and says to move the mouse off the window

#### Scenario: Two hovers at once
- **WHEN** another hover moves the pointer elsewhere during the watch, and no tip opens
- **THEN** the reply names the other hover, not the real mouse, and says to hover one control at a time

### Requirement: hover SHALL say why a code window opened no tip
When `hover` lands in a code window and no tip opens, the reply SHALL say where it landed, as a line, column and the word
there or that the point is below the text, and what the editor asked for: each quick-info request recorded during the watch
with how it ended, or why none was asked. It SHALL state only what the editor and the protocol capture recorded.

#### Scenario: A server answers with nothing
- **WHEN** `hover` rests on a word and the language server answers the quick-info request with nothing to show
- **THEN** the reply names the word, the server and the request's capture sequence, and says it answered with nothing to show

#### Scenario: No server for the document
- **WHEN** no language server is registered for the document's extension
- **THEN** the reply says none is registered for those files, so none was asked

#### Scenario: A watch shorter than the editor's delay
- **WHEN** `dwellMs` is no longer than the editor's 400ms quick-info delay
- **THEN** the reply says nothing had been asked yet, and that `dwellMs` must exceed the delay plus the server's round trip

#### Scenario: A request still waiting
- **WHEN** the quick-info request has no answer when the watch ends
- **THEN** the reply says so, with how long it had waited, and that a longer `dwellMs` may see the answer

#### Scenario: A point below the text
- **WHEN** the point is below the last line of text
- **THEN** the reply says so, and that nothing was asked

### Requirement: Snapshot coordinates include popup overhang

By default, a snapshot SHALL include the client area and its open native popups at their relative screen positions,
including popups extending left of or above the window. The reply SHALL report the window origin in
full-image pixels as `windowOffsetX` and `windowOffsetY`, zero when no left or top overhang exists.
Tool descriptions SHALL explain how to map inspected window-relative bounds into both returned images.

#### Scenario: A menu extends left of the window

- **WHEN** an open native popup extends left of the captured window
- **THEN** the window is shifted right in the image to leave room for the overhang
- **AND** the reply reports that shift as `windowOffsetX`
- **AND** a window-relative x coordinate maps to `x * scale + windowOffsetX` in the full image
- **AND** in the inline copy it maps to `(x + windowOffsetX / scale) * inlineScale`

### Requirement: Automation SHALL be able to set the lock-key state a running program reads
In a DEBUG build, `set_lock_key` SHALL set a lock key on or off as running programs read it, without changing the
machine's keyboard, or return it to the keyboard's toggle. A StatusBar's key panels SHALL prefer a set state and
repaint when it changes. Every reply SHALL list all four keys with their state and its source, and a refused call SHALL
change nothing.

#### Scenario: Checking a Caps panel's on state
- **WHEN** a running form's StatusBar has a Caps panel and `set_lock_key` sets CapsLock On
- **THEN** the panel draws its text black, and the reply lists CapsLock as on with source Set

#### Scenario: Returning a key to the keyboard
- **WHEN** `set_lock_key` sets CapsLock to Keyboard
- **THEN** the panel follows the keyboard's own toggle again, and the reply gives that key's source as Keyboard on Windows

### Requirement: Snapshots show what the screen shows at any scaling

A snapshot SHALL draw the window and each popup as the compositor draws them on screen, so that text a control draws
after popping a clip appears at every display scaling. A window in no frame yet SHALL be waited for. If the compositor
gives no picture in time, the snapshot SHALL still be taken another way, and its `note` SHALL say so and that such text
may be missing.

#### Scenario: Clipped text at 150%

- **WHEN** a control draws text in a clip, pops it, and draws more text in another, and the display is at 150%
- **THEN** both texts are in the snapshot, where the screen draws them

#### Scenario: No picture from the compositor

- **WHEN** the compositor gives no picture of the window in time
- **THEN** the snapshot is still taken, and its `note` says it was drawn another way and may lack such text

### Requirement: Automation SHALL be able to start with a pathless project
The `--newproject-unsaved` launch flag SHALL create a Standard EXE and skip the startup dialog without saving
its project or component files. It SHALL take precedence over `--newproject` and a positional project path.
The existing `--newproject` flag SHALL continue saving to a unique temporary directory. `add_file` SHALL
leave new documents pathless and explain the null path and how to save them in its reply.

#### Scenario: Exercising an untitled document from launch
- **WHEN** the IDE starts with `--newproject-unsaved`
- **THEN** its initial form and project have no file paths
- **AND** opening the form's code uses its `untitled:` URI until it is saved

#### Scenario: A write needs a folder for the unsaved project
- **WHEN** a write tool refuses a pathless document's unarmed save picker and its project has no folder
- **THEN** the refusal SHALL name the missing project folder before suggesting file-dialog answers
- **AND** it SHALL explain that a document answer alone cannot help, and give the Save Project route:
  arm one absolute destination per unsaved form, then module, then project file (and group file last
  when needed) in an existing directory, then invoke the File menu's Save Project item with `invoke_menu_item` (`File/Save Project1`
  for the default project in English), discovering its actual localized name with `dump_visual_tree`
- **AND** the refusal SHALL leave the answer queue and document unchanged
- **AND** an armed destination refused for the missing project folder SHALL give the same route and keep the answer

### Requirement: Explicit automation names SHALL keep structural controls in the control view
The control-view collector shared by discovery and path resolution SHALL keep an element whose own
`AutomationProperties.Name` is set as a local value, in markup or code, and is not empty, as it keeps an
element with an AutomationId. A name set by a style or theme, and a peer name derived only from content,
SHALL NOT by themselves keep a structural wrapper, so a theme cannot insert segments into paths. The
existing `interactiveOnly` filter SHALL continue to apply.

#### Scenario: Finding a named border
- **WHEN** a border has explicit automation name `imlIcons`, no control type, provider or keyboard focus
- **AND** `dump_visual_tree` searches for `imlIcons` with `interactiveOnly: false`
- **THEN** the border is found and its returned path resolves through `inspect_element`

#### Scenario: A wrapper without an explicit automation name
- **WHEN** a structural wrapper has no AutomationId and no automation name of its own
- **THEN** it remains folded away even if its peer derives a name from content

#### Scenario: A name from a theme's style
- **WHEN** a theme's style setter names a structural wrapper, as Dock's theme binds each dock control's
  name to the dock's title
- **THEN** the wrapper remains folded away, whether the name is empty or not, and paths through it are
  unchanged

### Requirement: Named controls SHALL expose their visible labels
The control tree and single-control inspection SHALL retain x:Name as `name` when present and report the
peer's meaningful label as `label` when it differs. Paths SHALL retain their existing stable discriminators
and accept a label as an alternative discriminator; a TextBlock's data-bound text (SelectableTextBlock included)
is not stable, so such a text SHALL be emitted by position unless an AutomationId or x:Name identifies it. Discovery
searches SHALL include the label, and interaction replies SHALL use the meaningful label when available.

#### Scenario: Discovering a named menu
- **WHEN** a menu item has x:Name `ToolsMenuItem` and visible header `_Tools`
- **THEN** its node and inspection report `name: "ToolsMenuItem"` and `label: "Tools"`
- **AND** its emitted path ends in `MenuItem[ToolsMenuItem]`, while `MenuItem[Tools]` also resolves
- **AND** expanding it names `Tools` in the reply

#### Scenario: A data-bound text changes after discovery
- **WHEN** an unnamed text bound to data is dumped beside another text
- **THEN** its emitted path uses `Text[#index]`, and its `name` still reports its current text
- **AND** the same path resolves to the same control after its text changes
- **AND** its current label still resolves as an alternative discriminator
- **AND** a unique unnamed text uses bare `Text`; other unnamed texts use `Text[#index]`
- **AND** literals, resource references and TemplateBinding retain label discriminators
- **AND** a missing typed label with a same-type data-bound text sibling explains that such text changes,
  is addressed by position, and that the caller should dump again for its current path

### Requirement: Settle IDE command invokes before replying

For a successful `interact` invoke on an IDE Button or MenuItem, the reply SHALL wait for an exposed
running command task to complete or for a new modal dialog to open, up to two seconds. Tasks exposed
by async DelegateCommand and CommunityToolkit async relay commands SHALL be recognized. With no
running exposed task, the invoke SHALL allow one Background dispatcher pass, bounded by the same
limit. Running-program controls SHALL retain their program wait.

#### Scenario: A command opens a modal dialog after awaiting work
- **WHEN** an IDE button's command awaits work and then opens a modal dialog within two seconds
- **THEN** the reply's existing modalDialog note names it as opened during this call
- **AND** the invoke does not wait for the dialog to be answered

#### Scenario: A command outlasts the wait without opening a dialog
- **WHEN** the exposed task is still running after two seconds and no new modal dialog has opened
- **THEN** the detail says the reply preceded completion of the work and names the 2000 ms limit

### Requirement: Attribute window waits when settling running-form actions

An automation reply for a running form SHALL distinguish a handler waiting on a window from one suspended at a
time slice, breakpoint or asynchronous control call. Starting a window wait SHALL clear that handler's earlier
DoEvents loop mark, so a loop resumed by answering the window is waited for as work the action sets going.
A window already open before the action SHALL be considered by the program wait only when the program was
waiting on a window before the action.
Only a running form or a box marked by the program's own MsgBox or InputBox call SHALL opt into the
program wait. An IDE dialog SHALL use the IDE settling path even when a running form owns it.

#### Scenario: An IDE dialog over a running form
- **WHEN** interact toggles a checkbox in an IDE dialog owned by a running form
- **THEN** it reads the dialog's settled state through the IDE path
- **AND** it does not attribute that dialog's state to the program continuing

#### Scenario: Answer a window after an earlier DoEvents
- **WHEN** a handler calls DoEvents, waits at a MsgBox or modal form, then runs a finite DoEvents loop
- **AND** an automation action answers or closes that window
- **THEN** the reply waits for the loop to finish, up to the usual program wait limit

#### Scenario: An unrelated old dialog during a busy loop
- **WHEN** a watch finds the program between two DoEvents, with an unrelated dialog already open
- **AND** the action queues a handler that opens no window
- **THEN** the old dialog does not end the program wait or get named as holding the handler

### Requirement: Discovery and legacy clients share a stateless transport
The automation server SHALL support discovery for the 2026-07-28 protocol revision and SHALL keep both discovery
and legacy initialize clients stateless, without issuing an MCP session ID or offering a standalone GET stream.

#### Scenario: Discovery without initialization
- **WHEN** a client sends `server/discover` without first sending `initialize`
- **THEN** the server advertises `2026-07-28` among its supported versions and issues no MCP session ID

#### Scenario: Rebuild with an attached client
- **WHEN** the server restarts on the same endpoint after a client has connected
- **THEN** that client's next tool call is answered without a stale transport session

### Requirement: An array or object that arrives as text SHALL be refused naming a stale schema
When a string argument holds, as JSON, the array or object its parameter declares, the server SHALL refuse it, and
the refusal SHALL say that a client holding an older schema of the tool sends that, that retrying in the same session
sends it again, and that a new session loads the current schema. It SHALL NOT point the caller at the schema. A long
string in any refusal SHALL be shown by its length and its start.

#### Scenario: A parameter added after the session loaded the tool
- **WHEN** a session that loaded `answer_next_file_dialog` before it took `paths` sends `paths` as an array
- **THEN** the refusal names the stale schema and says a new session is needed, and nothing is armed

### Requirement: Integral argument overflow explains the storage limit
The server SHALL refuse an integral argument outside its parameter's storage range with the argument
name, supplied value, and whether it is larger or smaller than any whole number the argument can hold,
including the exceeded storage limit. It SHALL NOT present the storage range as the parameter's accepted range.
It SHALL include the parameter's declared guidance where available, and SHALL NOT expose serializer
locations or .NET type names for that overflow. Nothing in the tool SHALL run for the refused call.

#### Scenario: Hover dwell exceeds the integer range
- **WHEN** hover receives dwellMs 3000000000
- **THEN** the refusal names dwellMs and says it is larger than any whole number the argument can hold (2147483647)
- **AND** includes the declared 0 to 10000 ms dwell guidance

#### Scenario: A long integer is below its minimum
- **WHEN** an argument for a long integer parameter is -9223372036854775809
- **THEN** the refusal says it is smaller than any whole number the argument can hold (-9223372036854775808)

### Requirement: Visual-tree match replies SHALL explain unselected contents
A `dump_visual_tree` match reply SHALL name unselected document tabs when searching the IDE window,
and unselected Options pages when searching the Options dialog, and explain how to select them.
This note SHALL accompany both empty and nonempty matches, alongside any depth-limit warning.
A tab selected in any document area SHALL be excluded from the unselected list, regardless of focus.
A zero-match note SHALL list the searched fields in order: Name, label, AutomationId, ClassName,
ControlType, typeNameAsName and the DataContext type.

#### Scenario: An editor is behind a designer
- **WHEN** a match search runs with a code tab open but unselected
- **THEN** the note names that tab, says its contents are not in the tree, and directs the caller to `activate_document_tab`

#### Scenario: Two document areas each show a tab
- **WHEN** a match search runs with different tabs selected in two document areas and another tab unselected
- **THEN** the note names only the unselected tab, leaving out both shown tabs

#### Scenario: A setting is on another Options page
- **WHEN** a match search runs in Options with other pages unselected
- **THEN** the note names their category and page and directs the caller to expand the category and select the page with `interact`

### Requirement: Program wait replies distinguish running and queued handlers

Program wait replies SHALL name only events with handlers in the program and SHALL describe queued handlers
as waiting to run separately from handlers already started.

#### Scenario: Events arrive while a MsgBox holds a handler

- **WHEN** a handler is suspended at a MsgBox and other control events arrive
- **THEN** the reply names the suspended handler as still running
- **AND** events with handlers queued behind it are named as waiting to run
- **AND** events without handlers are omitted

### Requirement: A program Shell started SHALL have its windows readable, and no other process
`get_process_windows` SHALL describe the top-level windows of a process a VB6 program run in the IDE started with
`Shell`, and of the processes that one started, giving each one's state, visibility, bounds and whether it has the
foreground. It SHALL refuse any other process, a reused process ID included, SHALL say why a reply has no window, and
SHALL send nothing to any window.

#### Scenario: A program started minimized
- **WHEN** a program runs `pid = Shell("notepad.exe", 6)` and the caller passes that `pid`
- **THEN** Notepad's window is reported as Minimized and visible, with the window style Shell was given

#### Scenario: Another process
- **WHEN** the caller passes the ID of a process `Shell` did not start
- **THEN** the call is refused, naming the processes `Shell` did start

#### Scenario: A launcher that hands off
- **WHEN** the process `Shell` started has started the program and exited
- **THEN** the program's windows are read through it, and a reply with no window says whether the process exited, has
  no window yet, or its ID now names another process

### Requirement: A hover SHALL be able to leave the pointer for a snapshot
`hover` with `stay` SHALL leave the pointer on the point when its watch ends, so the control it landed on reads as under
the pointer and a tip it opened stays open, and `take_snapshot` SHALL draw that tip with the window. The reply SHALL say
whether the control reads as under the pointer once the move has settled, and what took it when it does not. The next
click, drag or hover in that window SHALL end a staying hover before it acts. A click, drag or hover in another window
SHALL end it too, and its reply SHALL name the window the pointer left. `inspect_element` SHALL report `isPointerOver`.
From a staying hover's move through its tooltip dwell and stay, real-device moves within 1 screen pixel of that
device's last recorded screen position SHALL be ignored before pointer-over preprocessing, including in popup
windows. Where screen coordinates are available, real positions SHALL be recorded before a stay too. Native Wayland input SHALL pass unchanged because its screen position
is unavailable. With no recorded position, the first move SHALL pass through; a move to a new position SHALL still take the
pointer back with the existing foreign-pointer reply. Other input and automation's own moves SHALL pass unchanged.

#### Scenario: A toolbar button's hover look
- **WHEN** `hover` with `stay` lands on a toolbar button that has a tip, with the real mouse off the window
- **THEN** the reply says the button reads as under the pointer, `inspect_element` reports `isPointerOver` true, and a
  snapshot draws its tip

#### Scenario: A resting real mouse restates its position
- **WHEN** a real mouse position was recorded before a staying hover, and the platform restates that screen position
- **THEN** the hovered control remains pointer-over and its tip stays open, including when the restatement arrives
  just after the tip opens during the dwell

#### Scenario: The next click ends it
- **WHEN** a click lands elsewhere in that window
- **THEN** the button no longer reads as under the pointer, and its tip is closed

### Requirement: hover SHALL carry optional modifiers on the pointer move
`hover` SHALL accept optional `modifiers` using the same names and separators as `press_key`. It SHALL carry
them on the move through the window's input or on the pointer events raised on the control, without sending key
events. Its reply SHALL name the modifiers carried and, with `stay: true`, say they applied to that one move and no
key is down. It SHALL refuse an unknown modifier before moving the pointer. An omitted or empty value SHALL have no
effect on the move or reply.

#### Scenario: Hovering a document link for a snapshot
- **WHEN** `hover` lands on a document link with `stay: true` and `modifiers: "Cmd"` on macOS or `modifiers: "Ctrl"` elsewhere
- **THEN** the editor receives the command modifier on the move and shows the link's hover look
- **AND** the reply names the modifier and says it applied to that one move and no key is down

### Requirement: Program wait replies SHALL say what a caller would otherwise guess
A reply that waits on a running program SHALL say when a handler it found running, held at a window or paused, has
finished, a Timer's left out. It SHALL name a form the program opened by its name, with its caption beside it where
that differs, and SHALL say which `window` reaches a window that holds a handler. `continue_program` SHALL say which
handlers it let finish.

#### Scenario: Answering a MsgBox
- **WHEN** a click's handler waits at a MsgBox titled "Question", and a later `interact` answers it
- **THEN** the click's reply says `window "Question"` reaches the box
- **AND** the answer's reply says the handler finished

#### Scenario: A form opened under another caption
- **WHEN** a click shows Form2, whose Load sets its caption to "Second"
- **THEN** the reply says the program opened `Form2 ("Second")`

### Requirement: interact SHALL turn the mouse wheel as a person does
`interact`'s `wheel` SHALL send wheel input through the target's window, a notch at a time, at a point on the target or
the centre of what shows of it, so the control's own wheel handling runs. Its reply SHALL say what scrolled, and how far,
or that nothing did. `scroll` SHALL NOT say a control has nothing to scroll when it draws a scroll bar of its own; its
refusal SHALL name that bar.

#### Scenario: A wheel over a list
- **WHEN** `wheel` turns 3 notches down over a ScrollViewer's content
- **THEN** the viewer scrolls down by its own wheel step, and the reply says how far it went

#### Scenario: A control that draws its own bar
- **WHEN** `scroll` finds no scroller for a control that draws a vertical scroll bar
- **THEN** the refusal names that bar and its position, with `set_range_value` and `wheel` as the routes that move it

### Requirement: A tool that needs a run engine SHALL say when none runs the project
While nothing is running and no run engine runs the startup project, as for a project an add-in read, every tool that
starts, drives or reads a run SHALL say so and name what can run it: each launch add-ins offer for it, as the
`invoke_menu_item` path that starts it, or, with none, how to run it under a debug adapter. A refusal SHALL say it in its
error and a report in its `note`. No tool SHALL report such a project as already running or as not loaded, and each SHALL
take this from the run engine.

#### Scenario: An add-in's project with a launch
- **WHEN** `run_project` is called without `runner` for an add-in's project that F5 cannot start, and an add-in offers a launch for it
- **THEN** the reply is an error naming the project and the add-in, and the launch's path under Run > Start Once With

#### Scenario: An add-in's project with no launch
- **WHEN** `step_into` is called with an add-in's project at startup, and no add-in offers a launch for it
- **THEN** the reply is an error that says so and names Run > Start External Debug Session and `answer_next_file_dialog`

#### Scenario: A tool that reads a paused program
- **WHEN** `get_locals` is called with an add-in's project at startup and nothing running
- **THEN** the refusal says no run engine runs it, and sends the caller to `run_project` only with a `runner` that an
  add-in offers for the project

#### Scenario: A tool that reports on a run
- **WHEN** `get_debug_state`, `get_watches`, `add_watch` or `get_last_runtime_error` is called with an add-in's project at startup and nothing running
- **THEN** its `note` says no run engine runs it

#### Scenario: A project the engine runs
- **WHEN** `get_locals` is called with nothing running and a project the engine runs at startup
- **THEN** the refusal says to set a breakpoint and call `run_project`, and `get_debug_state` has no note about an engine

### Requirement: run_project SHALL follow F5's runner choice
`run_project` SHALL follow the startup project's effective F5 choice. If F5 would ask, the tool SHALL refuse without
opening the chooser. It SHALL list the choices in the same order and by the same names as the chooser. The optional
`runner` argument SHALL select an offered name for this start only, or a launch by its id, which is the add-in's id, `/` and
the launch's title. Case SHALL be ignored only when nothing fits as written. A name that fits more than one runner SHALL be
refused with each one's id. A blank argument SHALL follow F5's choice, and an unknown name SHALL be refused with the
available names.

#### Scenario: F5 has no choice yet
- **WHEN** F5 would ask which runner to use and `run_project` is called without `runner`
- **THEN** the reply lists the runners and explains how to pass one as `runner`, and nothing starts or is saved

#### Scenario: F5 has no choice yet and no engine runs the project
- **WHEN** F5 would ask which of two add-in launches to use, and no run engine runs the project
- **THEN** the reply lists the launches once, in the chooser's order, and says once to pass one as `runner`
- **AND** it says no run engine runs the project, and gives each launch's Run > Start Once With path in the same order

#### Scenario: F5 makes and starts with an installed toolchain
- **WHEN** `run_project` is called without `runner` and F5 is set to make and start with an installed toolchain
- **THEN** the tool SHALL refuse without starting anything and name the project, the toolchain and the localized
  `invoke_menu_item` path under Run > Start Once With, including any suffix that identifies the chosen toolchain
- **AND** each add-in launch SHALL be asked once whether it claims the project
- **AND** the reply SHALL explain that the step tools cannot follow the built program and list the offered runners

#### Scenario: F5's make-and-start choice is unavailable
- **WHEN** `run_project` is called without `runner` and F5's chosen toolchain is unavailable
- **THEN** the tool SHALL fall back to the IDE's engine where available and name the unavailable choice in the reply

#### Scenario: A named runner for one start
- **WHEN** `run_project` is called with an offered runner name
- **THEN** it starts that runner through the usual code-trust checks and leaves the stored F5 choice alone

#### Scenario: Reporting the run
- **WHEN** `run_project` starts a runner
- **THEN** the reply names it and reports the observed state, and a fallback from an unavailable F5 choice says which choice was unavailable
- **AND** a launch reply points to `get_debug_state` for later state, or says when no session became active within the wait

### Requirement: run_project SHALL say which procedures wait to fail
When the program `run_project` started in the IDE is still running or paused as the reply is made, and its engine left
procedures that don't compile to their first call, the note SHALL say how many, and name each by module and member as
`get_call_stack` does, with its error's line and words. It SHALL list at most ten, then say how many more, and SHALL say
nothing when there are none (#7297).

#### Scenario: An event procedure that doesn't parse
- **WHEN** `run_project` starts a form whose `Command1_Click` has a syntax error in its body
- **THEN** the note says the program is running, and that one procedure doesn't compile, naming `Form1.Command1_Click`
  and the error's line

### Requirement: Run-control replies SHALL say what the program printed
For interpreter sessions, a successful reply from `run_project`, `stop_project`, `continue_program`,
`break_program`, a step or `run_to_cursor`, or from `interact`, `press_key`, `type_text` or `hover` acting on a running
program's form, SHALL give in `printed` what the program wrote with `Debug.Print` since its run began or a reply last
reported it, and its note SHALL say how much, or that it wrote nothing.
The buffer SHALL reset when the runner claims a new run, before any interpreter code can execute,
and SHALL NOT reset when that run becomes active or ends.
Output past 4000 characters SHALL keep its end, with the note saying how much was left out. For an external debug session, `stop_project` SHALL instead state that external
session output is not captured by this tool and direct the caller to the Immediate window.

#### Scenario: A program that prints as it loads
- **WHEN** `run_project` starts a program whose `Form_Load` prints two lines
- **THEN** `printed` holds the two lines, and the note says Debug.Print wrote 2 lines

#### Scenario: Load finishes before the run becomes active
- **WHEN** `Form_Load` prints without yielding before the runner has its run handle
- **THEN** the `run_project` reply retains that output in `printed`
- **AND** a subsequent silent run does not repeat it

#### Scenario: Nothing printed
- **WHEN** a program prints nothing before `stop_project`
- **THEN** the reply has no `printed`, and its note says Debug.Print wrote nothing

#### Scenario: A click on a running form
- **WHEN** `interact` clicks a button whose `Click` handler prints a line
- **THEN** the click's reply holds that line in `printed`, and a later `stop_project` does not report it again

#### Scenario: A hover on a running form
- **WHEN** `hover` raises a MouseMove handler that prints a line
- **THEN** the reply waits for what the hover set off and reports that line in `printed`
- **AND** a later `stop_project` does not report it again

### Requirement: Debug state SHALL describe the external session consistently
During an external debug session and after it ends, until another run starts, `get_debug_state` SHALL
report that session's state: Starting, Running, Paused (the adapter's Stopped), Ended or Faulted.
`running` SHALL be true only for Starting, Running or Paused, including while adapter cleanup is pending.
Known adapter reasons SHALL map to the documented stop-reason vocabulary; an unmapped reason SHALL
have a null `stopReason`. `adapterStopReason` SHALL retain the raw reason while paused.
The description SHALL explain that external `module` is a source path, `project` is absent, and
`set_next_statement` takes a module name instead.

#### Scenario: Disconnect is still pending after End
- **WHEN** the external session has ended but its adapter has not acknowledged disconnect
- **THEN** `get_debug_state` reports `running: false` and `state: Ended`
- **AND** `stop_project` does not claim that Debug.Print wrote nothing

### Requirement: Realized items SHALL be listed in item order
The control-view collector shared by `dump_visual_tree` and path resolution SHALL order an items
panel's own containers by their owning `ItemsControl` index. Children without an item index SHALL
follow those containers, retaining their relative visual-child order.

#### Scenario: Selection scrolls a virtualized list
- **WHEN** `interact` selects a row out of view and the list realizes rows around it
- **THEN** the dump lists those rows in item order, each once, and their paths resolve to those containers

#### Scenario: A selected row is visible near the top
- **WHEN** a selected row is the third row on screen
- **THEN** it follows the first two rows in the dump rather than appearing first because it was created first

### Requirement: An empty dump SHALL say why it is empty
A `dump_visual_tree` reply whose tree has no children, and is not `truncated`, SHALL say in its note whether the window or
node holds nothing showing, or whether `interactiveOnly` left out parts that show, and how many, so a caller can tell an
empty form from a filtered one.

#### Scenario: A running form with no controls
- **WHEN** a program's Form2 has no controls and is dumped with the defaults
- **THEN** the note says the window holds no controls, and that what is drawn on it shows in a snapshot

#### Scenario: A window holding only text
- **WHEN** a window holds only text and is dumped with `interactiveOnly` true
- **THEN** the note says how many parts the filter left out, and to pass `interactiveOnly` false to see them

### Requirement: Large discovery trees prioritize showing controls

A `dump_visual_tree` tree exceeding the 40,000-character tree budget SHALL first omit children below
hidden nodes, retaining the hidden nodes and marking omitted children with `truncated`. The requested
root SHALL retain its immediate children so a caller can retrieve more by rooting a subsequent dump at
an omitted branch. If necessary, the server SHALL then cut other branches to the greatest depth
that fits, retaining at least one level and preserving the active document subtree (to the requested
maxDepth) and its ancestors. If the active document alone prevents fitting, the note SHALL explain
that it remains over budget and advise scoping with `root`. The reply note SHALL explain each kind of omission and how to
retrieve the rest. A tree that fits SHALL remain unchanged; `match` searches SHALL search the unpruned
tree to the requested depth.

#### Scenario: Hidden toolbars compete with an open document
- **WHEN** a dump exceeds the budget and omitting hidden toolbar children brings it within budget
- **THEN** the visible document retains its full requested depth
- **AND** hidden toolbars retain addressable paths and `truncated` markers
- **AND** the note explains that hidden children were omitted and can be retrieved using `root`

#### Scenario: Visible chrome still competes with the designer
- **WHEN** a whole-IDE dump with a designer open remains over budget after hidden children are omitted
- **THEN** the active designer's subtree retains its controls to the requested depth
- **AND** other visible branches lose depth before the designer
- **AND** the note identifies the preserved active document and explains how to retrieve omitted branches

### Requirement: Pointer drags through interact

`interact` SHALL accept `to x,y` or `to <path>:x,y` after a `click` value's press point, button and
modifier keys. Release coordinates SHALL be relative to the target, or to the control at the pasted
`dump_visual_tree` path. The press SHALL establish implicit capture, allow press work to run, then send
several moves with the button held before releasing to the pointer capturer or the hit-tested control.
Each held move SHALL be input of its own, with the dispatcher's layout run before the next, as a real
pointer's moves are. The reply SHALL name the press landing, release point and recipient, and whether
capture routed the release. A drag that moves a tool or document SHALL also say what Dock moved, and
where. A drag pressed on one of Dock's drag areas, a tab or a tool window's title strip, that moves nothing
SHALL say the layout is unchanged; any other drag, such as one in the form designer, SHALL say nothing about
Dock, since it could not have docked anything. Combining `double` with `to` SHALL be refused before
pressing.

#### Scenario: Draw a toolbox control

- **WHEN** a toolbox control is selected and `interact` clicks the designer canvas with `20,20 to 100,60`
- **THEN** held moves show the drawing phantom and release places the control using the drawn rectangle

#### Scenario: Release over a different control

- **WHEN** a drag names another control's path as its release destination
- **THEN** the destination coordinates are translated into window coordinates and release follows pointer capture

#### Scenario: Dock a tool window by dragging its title strip

- **WHEN** a drag presses a tool window's title strip and releases over the centre of another dock
- **THEN** Dock's drop target, added on the first held move, has been laid out by the release, and the tool joins that dock
- **AND** the reply says Dock moved it, from where to where

#### Scenario: A drag that docks nothing

- **WHEN** a drag pressed on a tool window's title strip releases where no drop target is
- **THEN** the reply says the layout is unchanged, so nothing was docked

### Requirement: Disabled interaction targets explain their refusal
The server SHALL refuse `interact` provider and pointer actions on an effectively disabled target before
acting, naming the control, `"isEnabled": false`, and the refused action, and stating that nothing was
done. The refusal SHALL name the disabling container when enablement is inherited. When a modal dialog
blocks the window, it SHALL name the dialog and direct the caller to find and answer it first. Reflection
actions `invoke_command` and `set_property` SHALL continue to act on the view model.

#### Scenario: Invoking a disabled toolbar button
- **WHEN** `interact` invokes a showing button disabled directly or through its container
- **THEN** the reply explains that it is disabled and nothing was done, without reporting an exception

#### Scenario: A disabled Frame contains an enabled button
- **WHEN** a caller acts on a button whose Frame disables it
- **THEN** the refusal names the Frame and the action, and nothing is done

#### Scenario: A reset prompt disables the running form
- **WHEN** a caller acts on a control while a modal reset prompt disables its window
- **THEN** the refusal names the blocking dialog and directs the caller to answer it
- **AND** nothing is done

### Requirement: The tools SHALL NOT answer a security prompt or widen a security grant
No automation verb SHALL answer a security prompt: a question asking the person whether to trust code or give a consent,
such as Run's code-trust question, an add-in's consent, a server's file or launch, a save outside the project, a program
folder on another computer, or AI Chat's approval of another agent's action. That covers `interact`'s provider, pointer
and reflection verbs, `close`, `press_key` and `type_text`, whether aimed at the prompt or reaching it through keyboard
focus. Reading it, scrolling it and opening its details SHALL stay allowed, and `take_snapshot`, `dump_visual_tree` and
`inspect_element` SHALL still show it. No verb SHALL widen a security grant: tick Start Automation or load-unsigned
add-ins, enable an add-in, or change a server's AI Chat tools choice, through its control, its view model's property or
its command. A change that narrows a grant SHALL stay allowed. `answer_next_file_dialog` SHALL refuse a path that reaches
HexIDE's profile folder, this launch's or the person's own, by any spelling or link. The refusal SHALL say why and that
the answer is the person's, in every build.

This keeps the tool surface honest: a client misled by text it read can't approve a consent in one call. It is not a
sandbox, since a client that writes a module and runs it already runs code as the person, which turning automation on
accepts.

#### Scenario: Pressing Allow on an add-in's consent
- **WHEN** `interact` invokes, clicks or presses a key on the add-in consent dialog's Allow
- **THEN** it is refused, saying the dialog is a security prompt whose answer is the person's, and the dialog stays open

#### Scenario: Ticking Start Automation in Options
- **WHEN** a caller toggles or clicks the unticked Start Automation box, or sets the page's `StartAutomation` to true
- **THEN** it is refused, and the box stays unticked
- **AND** unticking it is allowed

#### Scenario: Saving a file into the profile folder
- **WHEN** `answer_next_file_dialog` names a path in HexIDE's profile folder, or a link to it
- **THEN** no answer is armed, and the reply says why

### Requirement: Code-window pointer input SHALL identify its document position
`interact` SHALL report the 1-based document line and, over text, column for `click`, `double_click`
and drag endpoints in a code window or its margins, with the identity `<project>/<document>` and any
breakpoint or bookmark at the press. When an element covers the text, the reply SHALL instead name
the sticky procedure header or other covering control and the document line it covers, without
presenting it as a text position. Pixel coordinates SHALL remain accepted. These targets SHALL also
accept `line:N` and `line:N,col:M`, scroll an off-screen position into view and use its rendered glyph
position, including code-lens spacing. A line outside the document SHALL be refused with its line count.

#### Scenario: A code lens changes the pixel-to-line mapping
- **WHEN** a code lens has added space before a click in a code-window margin
- **THEN** the reply reports the line under the actual point, using the margin's rendered lines
- **AND** `line:5` aims at line 5 with that spacing in place

#### Scenario: A sticky header receives a click or drag press
- **WHEN** a click or drag starts on a sticky procedure header covering a code-window line
- **THEN** the reply names the header and says which document line it covers
- **AND** the press is not described as a line and column reached in the text

### Requirement: A click SHALL move the pointer there before it presses
`interact`'s `click` SHALL raise a pointer move at the point on the element it presses before the press, as a person's
pointer arrives first, so a running form's MouseMove comes before its MouseDown. A click where the last click left the
pointer, in the same window, SHALL move nothing first, as a still pointer sends no move. The reply SHALL say which.

#### Scenario: A click on a running form's button
- **WHEN** `click` presses Command1, which logs its mouse events
- **THEN** they run MouseMove, MouseDown, Click, MouseUp, MouseMove (Button 0), as a real pointer's left click on it runs them

#### Scenario: A second click at the same point
- **WHEN** `click` presses again where the last click left the pointer
- **THEN** no move comes before the press, and the reply says the pointer was already there

### Requirement: A press that closes its window or removes its target SHALL report what happened
If a press closes its window, the driver SHALL report success, name the window and press, and say
it sent no release. No remaining press is sent. In an open window, it SHALL release to the pointer
capturer or the control under the release point. If the press target left the tree, the reply SHALL
name it, the first or second press and any release recipient. If neither a capturer nor a control
at the release point is available, the driver SHALL report a release failure.

#### Scenario: A floating title docks on its second press
- **WHEN** a double click's second press closes the floating tool window
- **THEN** the reply reports success naming that window and the second press
- **AND** no release is sent after closure

#### Scenario: A first press removes its target
- **WHEN** the first press removes the element it reached while the window stays open
- **THEN** the release reaches the capturer or the control under the release point, and the reply names it and the removed target
- **AND** for a double click the second press follows the normal hit-test at that point

#### Scenario: A Line moves and its pressed image disappears
- **WHEN** a drag of a Line in the designer removes the image the press reached
- **THEN** the release reaches the ResizeAdorner that captured the pointer, including when `release` ends a held drag
- **AND** the reply names the removed image and the adorner that received the release

### Requirement: A click on a mirrored window SHALL say that it went past Windows' mirroring
On Windows, when the window `click` presses in has `WS_EX_LAYOUTRTL`, the reply SHALL say that the window is mirrored and that
the press was raised at the layout point, past the mirroring with which Windows hands a real mouse's messages to such a
window, so a caller is not told that a person's click reaches the same control (#4102).

#### Scenario: A click on a right-to-left message box
- **WHEN** `click` presses Cancel on a message box whose window has `WS_EX_LAYOUTRTL`
- **THEN** the reply names the mirroring, and a click on a window without it carries no such note

### Requirement: A double click's second press SHALL land where the first did
The second press of `click` with `double` SHALL go to whatever takes the pointer at the first press's point when it is
sent, with a click count of 2, even when the first click replaced what it landed on or the addressed control. It SHALL be
refused only when the window is hidden or closed, or nothing takes the pointer there. When the second press reached a
different element from the first, the reply SHALL say so and name it.

For a double click, the driver SHALL control raw button-event timestamps so that the second press stays within the
host's double-click interval regardless of time spent in handlers or waiting for frames. Plain clicks SHALL retain
real timestamps (#3167).

#### Scenario: A slow first click
- **WHEN** the first click's handlers block longer than the host's double-click interval
- **THEN** the second press still has click count 2 at the same point
- **AND** a running form receives exactly one DblClick in the measured event order

#### Scenario: A control that rebuilds itself on a click
- **WHEN** `click` with `double` targets a Toolbar that replaces its buttons on each release
- **THEN** the second press reaches the new button at that point, with a click count of 2
- **AND** the reply says the first click replaced what it landed on, and names where the second press went

#### Scenario: A drag that could not have docked

- **WHEN** a drag in Dock's layout is pressed off Dock's drag areas, as a form designer drag is
- **THEN** the reply says nothing about Dock

### Requirement: A drag's button can be held between calls

A `click` drag with `hold` SHALL stop after its held moves with the button still down at the `to` point. While it is
held, every tool's reply SHALL carry a `heldButton` note saying where and what has the capture, and `click`,
`double_click` and `hover` SHALL be refused without pressing or moving anything. `release` SHALL let it go, after held
moves to any point it is given, with an unheld drag's reply, and SHALL be refused when nothing is held.

#### Scenario: Hold a draw to see its preview

- **WHEN** a toolbox control is selected and `interact` clicks the designer canvas with `20,20 to 100,60 hold`
- **THEN** the drawing phantom shows at the drawn rectangle, nothing is placed, and the reply says the button is still held
- **AND** `release` then places the control an unheld drag to the same point would

#### Scenario: Release at a further point

- **WHEN** `release` is given `140,90` while a draw is held at `100,60`
- **THEN** held moves go to `140,90` before the release, and the control is drawn to it

#### Scenario: A second press while the button is held

- **WHEN** `click` or `double_click` targets any control, or `hover` is called, while a button is held
- **THEN** the call is refused, nothing is pressed or moved, and the refusal says to `release` first

### Requirement: An idle or orphaned hold ends without a stray drop

After 120 seconds with no tool call, a held button SHALL be abandoned, not released where it is held: Escape SHALL go
to the focused control in its window, then held moves SHALL return to the press point and the button SHALL be released
there. The next reply's `heldButton` SHALL say so, and, for a press in the form designer, whether the designer recorded
an undo step anyway. A hold whose window closes SHALL be dropped without a release, and the next reply SHALL say why.

#### Scenario: An idle hold is abandoned

- **WHEN** no tool is called for 120 seconds while a button is held
- **THEN** Escape is sent, the pointer moves back to the press, and the button is released there
- **AND** a Dock drag docks nothing and a designer move ends where it began, while a resize snaps to the grid and a draw
  still places a control, and the next reply's `heldButton` names any undo step the designer recorded

#### Scenario: The held window closes

- **WHEN** the window a button is held in closes
- **THEN** the hold is dropped without a release, and the next reply's `heldButton` says the window closed

### Requirement: Properties category expansion

Categorized Properties rows SHALL expose an expand/collapse provider driven by the category's open state. Their toggle SHALL use the localized category header as its accessible name. `inspect_element` SHALL report `expandCollapseState` from an available expand/collapse provider.

#### Scenario: Opening and closing a category row
- **WHEN** `interact` expands or collapses a showing category row
- **THEN** its open state and property visibility follow the requested state
- **AND** repeating the action succeeds without toggling the state
- **AND** inspection reports the current expansion state, including after using the category toggle

### Requirement: A key pressed with modifiers SHALL press each modifier's own key around it
`press_key` with modifiers, and `type_text` in keyboard mode typing a capital, SHALL send each modifier's own key
down before the key and up after it, in reverse, as a person's chord does. Each event SHALL carry the modifiers held
at that moment, so a modifier key's own down reports itself held and its up does not. The reply SHALL name them.

#### Scenario: Shift+K on a running TextBox
- **WHEN** `press_key` presses K with Shift on a TextBox that logs its key events
- **THEN** they run KeyDown 16 with mask 1, KeyDown 75 with mask 1, KeyUp 75 with mask 1, KeyUp 16 with mask 0

#### Scenario: A capital typed as keys
- **WHEN** `type_text` types K in keyboard mode
- **THEN** Shift's own KeyDown comes before K's and its KeyUp after K's, and the reply says so

### Requirement: press_key SHALL type the character a key types
`press_key` SHALL send the character a key types, as text of its own between the key's KeyDown and KeyUp, as a
platform sends a person's press. It SHALL send none with Ctrl, Alt or Meta held, and none for a control character,
which no platform sends as text. It SHALL send none after a KeyDown that the window handled, as Avalonia sends none, and
`type_text`'s keyboard mode SHALL do the same (#8048). In a code window the key SHALL be judged as typing is. The reply SHALL
say what was typed, or that the window handled the key and no text followed.

#### Scenario: Shift+K on a running TextBox
- **WHEN** `press_key` presses K with Shift on a TextBox that logs its key events
- **THEN** they run KeyDown 16, KeyDown 75, KeyPress 75, KeyUp 75, KeyUp 16, and the TextBox holds K

#### Scenario: A command chord
- **WHEN** `press_key` presses A with Ctrl
- **THEN** no text is sent, and a running TextBox's KeyPress is the 1 its runtime makes from the KeyDown

#### Scenario: A letter something else takes
- **WHEN** `press_key` presses K on a focused TextBox, and the window handles K's KeyDown before the TextBox sees it
- **THEN** the TextBox's text is unchanged, and the reply says the window handled the key and it typed no text

### Requirement: type_text SHALL send keys to a control that takes typing itself
In keyboard mode, `type_text` SHALL send its keys to the addressed control when nothing under it is a text box and it
takes focus, as a person's keyboard sends them, and SHALL judge it by what it did with them, not by its class. When it
handled the text of none of the keys that type a character, the reply SHALL say so, and that their KeyDown and KeyUp
were raised. A control that does not take focus SHALL be refused, saying that a person's keys could not reach it.

#### Scenario: A running form's RichTextBox
- **WHEN** `type_text` types `abc` in keyboard mode into a running RichTextBox, whose KeyPress and Change log
- **THEN** each key runs KeyPress and the edit runs Change, and the RichTextBox holds `abc`

#### Scenario: Document mode
- **WHEN** `type_text` in its default mode addresses a control that takes typing itself
- **THEN** it is refused as having no text surface, and the refusal names keyboard mode

### Requirement: A type_text write into a TextBox SHALL be drawn as written
In its default mode, `type_text` SHALL commit what it writes into a TextBox so that the box draws the text it then
holds, in a live, focused window as in a headless one, and not the text it held before the write.

#### Scenario: The Find dialog's box
- **WHEN** `type_text` in its default mode writes `Form` into the focused Find What box
- **THEN** a snapshot of the dialog shows `Form` in the box, with the caret after it

### Requirement: Escape SHALL retain focus in an ancestor's attached popup
For unmodified Escape, `press_key` SHALL retain keyboard focus in an open attached menu or flyout whose
placement target contains the addressed control, and SHALL name the popup receiver's window-rooted path
in the reply. Other keys SHALL keep their existing focus routing. An addressing walk that stalls SHALL
return the current node's path only if the receiver is its visual descendant (folded into that addressable
ancestor); otherwise it SHALL omit the path rather than name an unrelated control.

#### Scenario: A tree node with its tree's context flyout open

- **WHEN** the TreeView's ContextFlyout has keyboard focus and `press_key` sends Escape to a node under that tree
- **THEN** Escape reaches the focused popup control without moving focus to the node first
- **AND** the flyout closes and the reply names the popup receiver's path

#### Scenario: A Watches row with its tree's context menu placed inside the row

- **WHEN** the Watches tree's ContextMenu has focus and `press_key` sends Escape to its watch row
- **THEN** the reply names the menu at the tree's `ContextMenu` path, and the menu closes

### Requirement: Typing replies wait for the editor's language-server work
`type_text` in keyboard mode and `press_key` SHALL wait up to 2 s for pending completion, parameter-info
and on-type formatting work after each key, including applying or discarding formatting edits, before
reporting the caret. A reply that reaches that budget SHALL say that work may still change the editor.
A key with no pending work SHALL incur no fixed delay.

#### Scenario: A line break receives an on-type formatting edit
- **WHEN** either tool sends Enter and the language server indents the new line and adds `End If`
- **THEN** the reply reports the caret after that edit and an immediate document read includes the edit

#### Scenario: The automation budget expires
- **WHEN** the editor's language-server work has not settled within the automation budget
- **THEN** the reply names the outstanding work and warns that the editor may still change

### Requirement: press_key reads a chord written as one key
`press_key` SHALL read a `key` written as a chord, such as `Ctrl+H`, as its last part, with the parts before it
as modifiers added to any `modifiers` given, and its reply SHALL say how it read the chord. A chord whose leading
parts are not all modifiers SHALL be refused before anything is pressed, naming the part that is not one.

#### Scenario: A chord written as one key

- **WHEN** `press_key` is called with `key` `Ctrl+H` and no `modifiers`
- **THEN** it presses H with Control
- **AND** the reply says `'Ctrl+H' was read as key 'H' with modifiers 'Ctrl'`

#### Scenario: A chord with a part that is not a modifier

- **WHEN** `press_key` is called with `key` `A+B`
- **THEN** nothing is pressed, and the refusal says `A` is not a modifier

### Requirement: Adorners are addressed under the element they adorn
The control view SHALL list an adorner under the element it adorns, after that element's own children, and not where
its adorner layer sits, so its paths read as the screen does and round-trip through `Resolve` and `PathWithin`. An
adorner SHALL be folded away as any wrapper is unless it, or something in it, is meaningful. The designer's draw
preview, its rubber band, a selected control's resize adorner and the adorner's eight grab handles SHALL carry
AutomationIds, so the dump lists them and `inspect_element` reads their bounds.

#### Scenario: A selected control's grab handles

- **WHEN** a control is selected in the form designer
- **THEN** `…/ListItem[Command1]/None[ResizeAdorner]` and its handles, such as `None[PART_BottomRight]`, are in the dump
- **AND** a `click` drag on a handle resizes the control

#### Scenario: The draw preview

- **WHEN** a toolbox tool is selected
- **THEN** `NewControlSpawner` and its `NewControlSpawnerPhantom` are in the dump, the preview marked hidden until a draw shows it

#### Scenario: An adorner with nothing meaningful in it

- **WHEN** an element's adorner has no AutomationId and holds nothing meaningful
- **THEN** the dump adds nothing for it

### Requirement: Control identity in interaction replies

The shared control description used by interaction replies SHALL append the control's Avalonia name
in brackets to its concrete type, falling back to its automation id when the name is empty, and to
the bare type when neither identifier exists. This includes click press/release descriptions and
disabled-window refusals.

#### Scenario: Running form control identified in click and refusal

- **WHEN** a caller clicks a running form's `Button[cmdMark]`, whose concrete type is `VBCommandButton`
- **THEN** the click reply describes it as `VBCommandButton[cmdMark]`
- **AND** a click refused because a modal dialog disables its window uses the same description

#### Scenario: Toolbar button identified without an Avalonia name

- **WHEN** a caller clicks an unnamed button whose automation id is `Standard.OpenProject`
- **THEN** the reply describes it as `Button[Standard.OpenProject]`

### Requirement: External session run control

The run-control tools SHALL use the Debug menu's external routes for Step Into, Step Over,
Step Out, Continue and Break. Set Next Statement SHALL use capability-gated gotoTargets/goto
with the named saved document's source path. Replies SHALL wait up to two seconds for the
new stop's stack and report its top source frame, running or ended. Adapter refusals SHALL
include the adapter's message and say whether stopped inspection was kept. External Run To
Cursor SHALL refuse with an explanation that the route lacks one-shot breakpoint support.

#### Scenario: Step an external session

- **GIVEN** an external debug session is stopped
- **WHEN** `step_into` is called
- **THEN** the menu route sends `stepIn`
- **AND** the reply reports the next stopped frame's source path and line when available within the wait

#### Scenario: Adapter refuses a resume

- **GIVEN** a stopped external session with inspection visible
- **WHEN** the adapter refuses the tool's resume command
- **THEN** the reply includes the adapter's message and says that inspection was kept

#### Scenario: Move to a named source document

- **GIVEN** an external adapter supporting gotoTargets and a saved module
- **WHEN** `set_next_statement` names that module and a valid source line
- **THEN** gotoTargets receives the document's file path and line, followed by goto for the returned target

### Requirement: Activation accepts carried names and unsaved captions

`activate_document_tab` and `close_document_tab` SHALL resolve `name` through the same lookup as `open_file`,
including carried files, module precedence and ambiguity refusals with candidates and `project`, so every
`document` that `get_document_tabs` names can be passed to either. `activate_document_tab` SHALL activate an existing tab,
and SHALL refuse a document without an open tab. When `title` has no exact match, it SHALL also try removing
a trailing unsaved `*` marker and the spacing before it. This match SHALL retain duplicate-tab refusals,
and a successful reply SHALL explain that the title leaves the unsaved marker out.

#### Scenario: Activate a carried file

- **WHEN** `name` identifies a carried file with an open tab
- **THEN** that tab is activated

#### Scenario: Close a carried file

- **WHEN** `close_document_tab` is passed the `document` and `project` that `get_document_tabs` gives a carried file's tab
- **THEN** that tab is closed

#### Scenario: Activate using an unsaved caption

- **WHEN** no exact title matches the caption but removing its trailing unsaved marker matches one tab
- **THEN** that tab is activated and the note explains that the title omits the marker

### Requirement: A tab tool SHALL take a document's name passed as its title
`activate_document_tab` and `close_document_tab` SHALL, when `title` matches no tab, try it as a document name among the
open tabs. When exactly one tab shows that document, the tool SHALL act on it and its note SHALL say the title was taken
as a document name and that `name` is the parameter for a document. When several tabs show it, the tool SHALL refuse,
naming each, and SHALL say whether `project` or `type` picks one. When none does, the refusal SHALL list the open tabs.

#### Scenario: The name of a document one tab shows
- **WHEN** `activate_document_tab` is passed `title` "Var1" and the only tab showing Var1 is titled "Probe2 - Var1 (Code)"
- **THEN** that tab is brought to the front, and the note says "Var1" was taken as a document name

#### Scenario: A document with its code and designer open
- **WHEN** `title` names a document whose code and designer tabs are both open
- **THEN** the call is refused, naming both tabs and asking for `type`

### Requirement: Document tabs across split areas

When duplicate matches are tool tabs, the refusal SHALL direct callers to locate the intended tab’s close button with `dump_visual_tree` and invoke it with `interact`, rather than suggesting document names or projects.

The document tab tools SHALL enumerate every document area under the layout root in layout order. Each listed tab SHALL report a zero-based `area` identifying its document area. Activation and closing SHALL find tabs in split areas, and the active tab SHALL be the active dockable of the document area that has focus.

The `open_file` and `view_designer` replies SHALL report the opened tab's zero-based `area` in layout order.

#### Scenario: A tab moves into a split area
- **WHEN** the dock factory moves a document tab into a new document area
- **THEN** `get_document_tabs` includes it with its area's index
- **AND** `activate_document_tab` and `close_document_tab` can address it
- **AND** the closing state note counts tabs in all document areas

### Requirement: Tool-window paths survive language and project-name changes

Tool chrome, shown tool panes and tool tabs SHALL expose AutomationIds derived from their saved-layout
keys, using `Tool.<key>`, while retaining translated automation names. Shared chrome SHALL use the
sorted membership keys as `ToolGroup.<key+key>` so selecting another tab does not change its identity.
Floating tool hosts SHALL accept each contained tool's key as a window selector and list those keys
beside their title when an unknown window is requested. A path refusal SHALL mention floating tools
only when its failing segment names one, and SHALL explain translated names and stable ids when a
segment fails in a non-English IDE.

#### Scenario: A German tool with an English-source stable path

- **WHEN** a caller resolves the dumped `TitleBar[Tool.locals]/Pane[Tool.locals]` segments after switching to German
- **THEN** the same shown tool is reached and its automation name remains translated

#### Scenario: A floating Immediate window

- **WHEN** Immediate is floating in a German IDE and the caller selects `window: "immediate"`
- **THEN** the floating host is reached regardless of its translated title

### Requirement: Keyboard tools observe the code window's refusal after delivery

`type_text` in keyboard mode and `press_key` SHALL deliver an attempted edit to the code window before
judging its protected regions. When the key leaves the document unchanged in a protected region, the
reply SHALL say "refused by the code window", quote the status-bar message only when the key advanced
the message counter, or say "which gave no message" when it did not, and report the caret offset and
once that nothing was written. Keyboard typing SHALL stop after that sent key and identify the unsent
remainder. Document-mode typing SHALL keep its pre-check and existing replies.
`press_key` SHALL recognise the IDE keymap's Delete Line chord as an edit, and SHALL report
protected text left by Paste, Cut, Delete Line or indentation over a selection that takes in protected text
(the header or a member’s Attribute lines), as it does for Delete/Back. Indentation SHALL name protected
lines it left as they were, including when the selection starts at column 1 of their declaration. A partial-edit
reply SHALL give the caret once, with single spaces and clean punctuation.

#### Scenario: A character in a protected region

- **WHEN** either keyboard tool sends a character in a form header, member Attribute run or hanging Attribute run
- **THEN** the window's text-entering handler runs, its refusal message is reported, and the document stays unchanged

#### Scenario: A run becomes protected during typing

- **WHEN** earlier keys create an Attribute run and the window refuses the next key
- **THEN** the reply identifies that key as sent, keeps the earlier text and sends nothing after it

#### Scenario: A silent refusal while an earlier message still shows

- **WHEN** a refused key sets a status message and a later refused Backspace sets none before it expires
- **THEN** the later reply says the code window gave no message, without quoting the earlier reason

#### Scenario: Paste, cut or Delete Line leaves protected text in a selection

- **WHEN** `press_key` sends Paste, Cut or Delete Line over editable and protected text
- **THEN** the code window performs the edit and the reply names the protected text left from the selection

#### Scenario: The keymap's Delete Line is refused

- **WHEN** `press_key` sends the IDE's Delete Line chord on a protected Attribute line and the document stays unchanged
- **THEN** the reply reports the code window's refusal and the caret, rather than reporting only a successful press

#### Scenario: Whole-line indentation leaves Attribute lines as they were

- **WHEN** `press_key` sends Tab, Shift+Tab or the keymap's Indent chord over a selection from column 1 of a declaration through its Attribute lines and a body line
- **THEN** the code window indents editable lines and the reply names the protected lines it left as they were, with the caret reported once

### Requirement: Tool pane title menu interaction

`interact` SHALL route `expand` and `collapse` on a docked tool pane's title bar to its
`PART_Border` pane menu, verifying the popup state rather than the title-bar provider's state.
If the menu part cannot be reached deterministically, it SHALL refuse and name `PART_Border`.

#### Scenario: Expanding and collapsing a tool pane title
- **WHEN** a caller expands the docked Immediate pane's title bar
- **THEN** the pane menu opens with Float, Dock as Tabbed Document and Close, and the reply identifies the menu
- **AND** collapsing the same title bar closes the menu, or says there is nothing to close
- **AND** no unreported popup is left to intercept the next pointer press

### Requirement: Explicit activation SHALL stay within an already active HexIDE process

`set_window_state` SHALL accept optional `state` (default null) and `activate` (default false) on the wire.
With neither a state nor activation it SHALL refuse with instructions. Activation SHALL be refused before
any mutation when no HexIDE window is active, or, on Windows, when the foreground window belongs to another
process. A modal covering the target SHALL be named and refused, including when the target is the IDE.
The tool SHALL wait at most one second for platform activation and report the target's `isActive` and the
previously active window's name and current `isActive`; a timeout SHALL not claim success.

#### Scenario: Switching from a floating tool to the IDE
- **WHEN** a HexIDE floating window is active and `set_window_state(window: "ide", activate: true)` is called
- **THEN** the IDE's platform activation is requested without changing its state
- **AND** the reply reports whether the IDE activated and whether the floating window is still active

#### Scenario: A click does not activate its window
- **WHEN** `interact` presses on an inactive window and that window remains inactive after release
- **THEN** its reply SHALL say activation did not move, name any window still active, and point to
  `set_window_state` with `activate: true`

### Requirement: External inspection and breakpoint tools

While an external session is active, `get_call_stack`, `get_locals`, `evaluate`, `add_watch` and
`get_watches` SHALL use the same frames, variables, Immediate evaluation and external watch store
as the IDE windows. Replies SHALL preserve the tools' result shapes, omit unavailable source or
project fields and explain the adapter frame context. Running inspection SHALL refuse with guidance
to use `break_program` or a breakpoint. External watches SHALL support Expression watches only.
External `evaluate` SHALL report adapter refusals as `success: false` with the adapter message as
`error`. Its successful result SHALL concatenate output delivered during the evaluation and the
response result, preserving text. Before building the reply it SHALL wait for UI delivery of events
already read, including output read before the response but dispatched after it.
`set_breakpoints` and `clear_all_breakpoints` SHALL edit the editor's external breakpoint set and
report adapter verification, relocation, refusal and unsupported conditions after awaiting its replies.
`get_breakpoints` SHALL read that same external set, with its conditions, so it agrees with the editor.

#### Scenario: Inspect a stopped external session

- **WHEN** an inspection tool is called with an external session stopped in a selected frame
- **THEN** its reply contains that adapter frame's data or evaluation, as the corresponding IDE window does

#### Scenario: Inspect while running

- **WHEN** an inspection tool is called while the external session runs
- **THEN** its reply explains that inspection requires a stop and names `break_program` or a breakpoint

#### Scenario: External REPL prints its result

- **WHEN** the adapter sends output before an empty evaluate response, with UI delivery still queued
- **THEN** `evaluate` waits for that delivery and returns the printed text
- **AND** a nonempty response result is appended after the output when both have text

#### Scenario: External REPL refuses a line

- **WHEN** the adapter answers evaluate with `success: false`
- **THEN** the tool returns `success: false` and the adapter message as `error`
- **AND** the Immediate window continues to display the adapter message

#### Scenario: Replace external breakpoints

- **WHEN** `set_breakpoints` replaces a saved document's lines and conditions
- **THEN** the adapter receives the editor's setBreakpoints request and the reply reports its verification and relocated lines
- **AND** `get_breakpoints` for that document returns the same lines and conditions

### Requirement: Click scrolls a clipped press point into view

`interact` with `click` SHALL bring a clipped press point into view and wait for layout and a frame
before pressing. Its reply SHALL name scroll viewers that moved. If the point remains clipped, it
SHALL refuse without pressing and name the clipping ancestor (#4558).

#### Scenario: A scrolled-out target has a cover at its old point

- **WHEN** a single or double `click`, or the press of a drag or hold, targets a control whose centre or supplied `x,y` is outside its scroll viewport
- **THEN** the target is brought into view before hit-testing and pressing
- **AND** the reply names the scroll viewers that moved

#### Scenario: A panel cannot reveal the press point

- **WHEN** `click` targets a point clipped by a panel that cannot scroll it into view
- **THEN** no pointer press is sent
- **AND** the refusal names what clips the point and says it could not be brought into view

#### Scenario: An in-view cover retains pointer behaviour

- **WHEN** another control covers an in-view target's press point
- **THEN** the click retains its existing success reply naming the cover it pressed
- **AND** this change leaves drag release targets, `wheel`, `hover`, `double_click` and non-pointer verbs unchanged

### Requirement: Native menu bar automation

The automation tools SHALL expose Avalonia's NativeMenu model through the reserved, case-insensitive
`window: "menubar"` scope in `dump_visual_tree`, `inspect_element` and `interact`, on every platform
including headless. Native paths, window selection, state, event order and refusals SHALL follow the
scenarios below. `invoke_menu_item` SHALL also reach the application menu by its title.

#### Scenario: Choose the bar window

- **WHEN** a tool reads the native menu bar
- **THEN** it lists the application menu first, titled with Application.Name or `Application` when empty
- **AND** it adds the single visible active window's NativeMenu items, or uses ForegroundWindow's `auto` choice when zero or several visible windows read active, falling back to the main window
- **AND** the reply names the selected window and the rule that selected it

#### Scenario: Address and inspect native items

- **WHEN** a caller dumps or inspects the menubar scope
- **THEN** paths start at `MenuBar` and use `MenuItem[header]` with access-key markers removed, or `MenuItem[#n]` for duplicate names, indexed from zero among that type
- **AND** a node's automationId is its native item's `AutomationProperties.AutomationId`: a running form's menus carry their code names there, and items that set none, such as the application menu's, have a null id
- **AND** a bare `#id` segment finds the first matching id ignoring case, depth-first below the current node, while `MenuItem[#n]` remains an index
- **AND** id paths retain the full ancestor-opening chain, and a dump rooted at one builds its children's paths from that root
- **AND** root, maxDepth, interactiveOnly and match work as on windows
- **AND** nodes report their own enabled state, and hidden state for invisible items and top-level items without submenus
- **AND** inspection reports checked state for checkable items
- **AND** separators have class NativeMenuItemSeparator, type Separator and no providers, and are omitted under interactiveOnly

#### Scenario: A Window path names a menu in the system menu bar

- **WHEN** a Window path fails with a no-child-matching reply on a window holding a NativeMenu, and its failing segment is either a menu code name as `#id` or type Menu or MenuItem (ignoring case)
- **THEN** the tools append a hint to the existing failure, preserving any auto-window note
- **AND** if that window is the bar window and the id has a caption path, the hint reads `{name}'s menus are in the system menu bar, not the window: use window: "menubar", as {captionPath} or MenuBar/#{id}`, spelling the id as the menu does
- **AND** for a Menu or MenuItem segment, or an id whose caption path cannot be placed, on the bar window the hint reads `{name}'s menus are in the system menu bar, not the window: use window: "menubar"; dump_visual_tree(window: "menubar") lists them`
- **AND** if another window is the bar window, the hint reads `{name}'s menus are in the system menu bar, not the window. window: "menubar" reaches the bar window's menus, and the bar window is now '{barTitle}', not {name}`, with `none` when no window is selected
- **AND** the driver-level failure stays unchanged, as do all other tool failures, including an unknown id or a window without a NativeMenu

#### Scenario: Invoke a running form's native menu

- **WHEN** Form1 is the bar window and exposes File › Open in its NativeMenu
- **THEN** a menubar dump includes `MenuBar/MenuItem[File]/MenuItem[Open]` after the app menu
- **AND** invoking that path opens ancestor submenus outermost first, raising NeedsUpdate then Opening, followed by Open's Click once through Avalonia's exporter bridge
- **AND** the application's root menu is opened on its path, while the window's root menu is not
- **AND** invoke raises no Closed; collapse raises Closed on the target's submenu

#### Scenario: A no-menu dialog is the bar window

- **WHEN** the selected bar window is a modal dialog without a NativeMenu
- **THEN** only the application's menu is contributed, without inheriting its owner's menus

#### Scenario: A submenu cannot be clicked

- **WHEN** invoke addresses a native item with a submenu, even an empty one
- **THEN** it refuses, names expand, and raises no Click
- **AND** expand opens ancestor menus then raises NeedsUpdate and Opening on the item's submenu, without clicking

#### Scenario: Native refusals explain the applicable action

- **WHEN** an item is disabled or hidden, or the requested verb does not apply
- **THEN** interaction refuses, naming the state or the applicable verbs
- **AND** a Window path under menubar, or a MenuBar path under a window, refuses and explains the scope to use

#### Scenario: Invoke the application menu by title

- **WHEN** invoke_menu_item's first segment names the app menu title
- **THEN** it resolves in that menu with the same invocation and refusal rules
- **AND** the main window's in-window route remains unchanged, including its no-menu-bar refusal
- **AND** an unknown first segment lists in-window menus followed by the app menu title
- **AND** running forms' native menus are reached through interact's menubar scope

#### Scenario: Explain the menu bar's limits

- **WHEN** the model is empty
- **THEN** the reply explains that HexIDE puts menus in the macOS bar only on macOS and names the windows
- **AND** hidden top-level leaves explain that macOS does not draw top-level items without submenus
- **AND** snapshot, typing, hover and key tools refuse the menubar scope, explaining that macOS draws it outside the windows and naming the three tools that reach it

### Requirement: No run-time error dialog SHALL outlive the run that stop_project ends
`stop_project` SHALL answer an open run-time error dialog with End once it has ended the program, and SHALL say so in its
note. When the run has ended by itself and left its dialog open, the call SHALL close it and succeed. The answer SHALL
have been acted on before the reply is sent, so it cannot end a program started afterwards. Any other dialog SHALL stay
open.

#### Scenario: A program halted at a run-time error
- **WHEN** a program has halted at its run-time error dialog and `stop_project` is called
- **THEN** the program ends, the dialog closes, and the note says both

#### Scenario: A dialog left by a run that has ended
- **WHEN** no program is running and a run-time error dialog is open
- **THEN** `stop_project` closes it, succeeds, and says the run had ended already

### Requirement: No program SHALL start behind a modal dialog
From design mode, `run_project`, the step tools and `run_to_cursor` SHALL refuse while a modal dialog is open, since a
person could not start a program behind it. The refusal SHALL describe the dialog, say that nothing was started, and say
how to go on: `stop_project` for a run-time error dialog, answering it for any other, or, for a security prompt, that the
answer is the person's.

#### Scenario: The last run's error dialog is open
- **WHEN** a run has ended with its run-time error dialog open and `run_project` is called
- **THEN** nothing starts, and the refusal says `stop_project` closes the dialog

### Requirement: A property the designer lacks SHALL be told from a misspelling
When `set_control_property` is passed a name that is no property of the designer's control, and the control's class says its
language has that property, the refusal SHALL say so, that nothing was changed, and that code may set it. Otherwise the
refusal SHALL say the property was not found, and SHALL suggest the one nearest name when one is within a slip or two.

#### Scenario: A form's AutoRedraw
- **WHEN** `set_control_property` is passed `AutoRedraw` for a form
- **THEN** the refusal says it's a property of VB.Form that the designer can't set, and suggests code that runs as the form loads

#### Scenario: A misspelt name
- **WHEN** `set_control_property` is passed `Captoin` for a form
- **THEN** the refusal says it was not found, and asks whether `Caption` was meant
