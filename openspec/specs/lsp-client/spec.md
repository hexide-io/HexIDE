# lsp-client Specification

## Purpose
Define how the IDE consumes language intelligence: through a single contract that hides the wire protocol,
the transport, and which server is answering, so the language backend can be replaced without touching the
editor.

VB6 had no language-server concept, so everything here is additive. The reason it is expressed as a narrow
contract rather than direct calls into a parser is that the backend is expected to change: HexIDE ships its
own syntactic server today, and the seam exists so an external backend with deeper analysis can take over
later without the editor noticing.

Two things aren't yet as written under *A lightbulb where a line has a quick fix*. Problems that a server published for an older text
count as the new text's, even where it names their version (#8978). And a server that never answers can keep the bulb away for what
another server publishes after that (#8980).

## Requirements

### Requirement: Document links in both editors

HexIDE SHALL declare document-link tooltip support and request links only from capable servers,
using the highest-priority claimant that answers. The code window and carried-file editor SHALL cache
links per document version, flush pending edits before each request, and invalidate them on analysis refresh. With the platform command modifier
held over a link, the editor SHALL underline its range, show its tooltip or target and use a hand cursor.

#### Scenario: Follow a loaded target

- **WHEN** a user command-clicks a link to a loaded member or carried file
- **THEN** HexIDE opens it through its show-document navigation path without moving the source caret
- **AND** a `#L<n>` or `#<n>` fragment places the target caret on the one-based line

#### Scenario: External or unresolved target

- **WHEN** a user command-clicks a link to a target no loaded document holds
- **THEN** the existing external-document policy applies unchanged, asking for web and mail links and refusing other schemes
- **AND** the status bar identifies the target as not open in HexIDE
- **WHEN** the link has no target
- **THEN** nothing is followed and no resolve request is sent

#### Scenario: Ordinary pointer use

- **WHEN** the command modifier is not held
- **THEN** links do not change the editor's pointer appearance or plain-click caret placement

### Requirement: Contributed server settings belong to the user's layer
A contributed server registration SHALL resolve settings per id: the user's whole object, otherwise a
profile default, otherwise the add-in entry's own `settings`, otherwise none. Profile files SHALL stay untouched. `workspace/configuration` SHALL
use the existing settings reader, including dotted sections and null for missing paths.

#### Scenario: A user object overrides a profile default
- **WHEN** a contributed server has both a profile default and a user object
- **THEN** configuration requests resolve the whole user object without deep merging

### Requirement: An add-in changes only its own server's settings
The connection SHALL expose `GetSettings()` and `SetSettingsAsync(JsonElement, CancellationToken)` for
its own id only. Writes SHALL require an object, persist to the user's settings, and use the existing
registry update path. A write after removal SHALL throw `ObjectDisposedException` without saving.

#### Scenario: An add-in changes its server's settings
- **WHEN** an add-in writes a changed object through its connection
- **THEN** only its server receives workspace/didChangeConfiguration
- **AND** subsequent configuration requests resolve the new object

### Requirement: Options exposes and resets contributed server settings
Options SHALL show each add-in's own servers by display name, read-only indented JSON, and localized
(default) or (none) labels. Reset SHALL be enabled only with a user object and SHALL remove it immediately,
notifying the running server with the resolved fallback or an empty object.

#### Scenario: A user resets the server's settings
- **WHEN** the user resets a server in the add-in's Options page
- **THEN** the profile's default or absent settings are restored and the running server is notified

### Requirement: Diagnostic project attribution in groups

With multiple loaded projects, the Diagnostics tool window SHALL show each diagnostic's
owning project and `get_diagnostics` SHALL return it in `project`. The owner SHALL be the
startup project if it lists the document, otherwise the first loaded project that lists it.
A shared document SHALL appear under that owner only. Switching the startup project SHALL
recompute attribution. Attribution SHALL NOT change server routing or editor diagnostics.

#### Scenario: Distinct and shared modules

- **GIVEN** two loaded projects listing their own modules and a shared module
- **WHEN** diagnostics arrive for those modules
- **THEN** each exclusive module names its own project and the shared module names the startup project
- **AND** both the Diagnostics window and `get_diagnostics` use that rule

#### Scenario: Startup changes

- **WHEN** the startup project switches to another project listing the shared module
- **THEN** existing diagnostics for that module name the new startup project
- **AND** if the startup project does not list a document, its first loaded owner is used

#### Scenario: Unknown document and single project

- **WHEN** a diagnostic names a document no loaded project lists
- **THEN** it has no project owner
- **WHEN** only one project is loaded
- **THEN** the Project column is hidden and automation reply field values are unchanged

### Requirement: Projects sharing a workspace artefact or import folder

For an entry declaring `workspaceArtifact` or `projectImport`, HexIDE SHALL write or import only the first
loaded project in each resolved host folder. It SHALL report a configuration problem in Tools > Language
Servers naming all projects sharing that folder, without rejecting the server entry. The problem SHALL
clear on the project-change debounce when the projects no longer share a folder.

#### Scenario: Two projects would replace the same descriptor

- **GIVEN** First and Second are loaded in that order from the same folder
- **WHEN** an entry generates a workspace artefact or imports projects
- **THEN** only First is written or imported for that folder
- **AND** a configuration problem names First and Second

#### Scenario: Projects move to separate folders

- **GIVEN** a shared-folder configuration problem is shown
- **WHEN** the projects acquire distinct folders and the project-change debounce completes
- **THEN** both projects are written or imported in their respective folders
- **AND** the shared-folder problem disappears


### Requirement: Carried-file completion and signature help

A carried-file editor SHALL offer completion and signature help from its claiming language servers,
only for capabilities each server advertises. It SHALL flush pending document edits before each
request, use the caret position, and detach its completion, snippet and signature-help handlers
without stacking them when the view is reattached. The code window SHALL share that component while
retaining its own completion position, commit keys and editing rules.

#### Scenario: Completion in a carried file
- **WHEN** Auto List Members is enabled and the developer types a letter with List members as you type on, types an advertised completion trigger, or invokes Complete Word
- **THEN** an advertising server's completion items appear
- **AND** Enter accepts an item without a line break, Tab also accepts, and Space closes the list without accepting
- **AND** with nothing selected, Enter closes the list and starts a new line, while Tab accepts the first item
- **AND** accepting a snippet selects its first stop and Tab advances through its stops

#### Scenario: Signature help in a carried file
- **WHEN** the developer types a claiming server's advertised signature-help trigger
- **THEN** the editor displays that server's signature help

#### Scenario: Neither capability advertised
- **WHEN** the claiming server advertises neither completion nor signature help
- **THEN** the editor sends neither request and opens neither popup


### Requirement: Carried-file hover and formatting

A carried-file editor SHALL share the code window's hover and formatting component and use only
advertised providers. Hover SHALL render Markdown with the same delay and cancellation. Formatting
SHALL flush pending edits, use Tab Width and spaces, apply each reply as one undo step, and reject
stale or read-only targets. Carried files SHALL NOT format on save. The code window SHALL retain
its own hover, guarded formatting and format-on-save.

#### Scenario: Hover in a carried file
- **WHEN** the pointer rests over text and a claiming server advertises hover
- **THEN** its reply appears in a tooltip with Markdown rendered
- **AND** leaving or detaching the editor cancels the pending hover

#### Scenario: Format a document or selection
- **WHEN** the developer invokes Format Document or Format Selection and a claiming server advertises the corresponding provider
- **THEN** its edits apply as one undo step
- **AND** edits are discarded if the document changes or the view detaches before the reply

#### Scenario: No hover or formatting providers
- **WHEN** no claiming server advertises hover, document formatting or range formatting
- **THEN** no hover request is sent and both formatting commands are disabled

#### Scenario: Read-only carried text
- **WHEN** formatting is invoked on a read-only editor
- **THEN** it refuses without editing the text and explains why

### Requirement: Carried-file highlights and navigation

A carried-file editor SHALL share the code window's document highlighting and navigation component.
It SHALL request highlights, definitions and declarations only for an open language-server document
and only when a claiming server advertises the corresponding capability.

#### Scenario: Highlight occurrences in a carried file
- **WHEN** the caret rests for 500 ms and a claiming server advertises document highlights
- **THEN** the editor draws the returned ranges with the code window's renderer
- **AND** moving the caret clears the highlights and cancels the previous request

#### Scenario: Go to Definition or Go to Declaration
- **WHEN** the developer invokes either command and a claiming server advertises its capability
- **THEN** the editor uses the first returned location
- **AND** it moves the caret, scrolls and focuses the editor for a location in the same file
- **AND** it delegates other locations to the editor service to navigate within the loaded project files
- **AND** the command works on read-only text without recording Last Position in the carried editor

#### Scenario: No highlight or navigation providers
- **WHEN** no claiming server advertises document highlights, definition or declaration
- **THEN** the editor sends no highlight request and both Go to commands are disabled


### Requirement: Opt-in restart on project membership changes
A server entry SHALL accept `restartOnProjectChange`, off by default. At the workspace-folder debounce,
projects with chosen workspace roots joining or leaving SHALL restart only an opted-in running connection through the registry's
restart path and reopen its known documents. Project membership SHALL be compared independently of
deduplicated workspace folders and source lists.

#### Scenario: A project joins or leaves a group
- **GIVEN** two loaded projects and a running server with `restartOnProjectChange: true`
- **WHEN** a project joins or leaves the group
- **THEN** that server restarts once after the debounce and its open documents are reopened
- **AND** other connections are not restarted
- **AND** the replacement initializes with the startup project’s `rootUri` and current `workspaceFolders`

#### Scenario: A connection was started without documents
- **GIVEN** an opted-in connection was started manually and has no open documents
- **WHEN** a project joins the group
- **THEN** its replacement starts even though there are no documents to reopen

#### Scenario: Two projects occupy one folder
- **GIVEN** an opted-in running server
- **WHEN** another project joins in a folder already represented in `workspaceFolders`
- **THEN** the membership change still restarts the connection

#### Scenario: The entry keeps the default
- **GIVEN** an entry without `restartOnProjectChange`
- **WHEN** group membership changes
- **THEN** its existing connection receives the normal capability-gated folder update without restarting

#### Scenario: A source list changes
- **GIVEN** an opted-in running server
- **WHEN** a source is added without changing the loaded projects
- **THEN** this setting does not restart the server


### Requirement: Registered watched-file notifications
The client SHALL advertise dynamic registration only for `workspace/didChangeWatchedFiles`, including relative-pattern support. It SHALL honour registration and unregistration per connection, discard registrations on disconnect, and log and refuse unsupported methods. String globs and relative patterns with URI or WorkspaceFolder bases SHALL honour create/change/delete masks. Workspace-relative string globs SHALL follow additions and removals of workspace folders; relative patterns SHALL retain their own base. A registration that would recursively watch a filesystem root, including through the existing ancestor of a missing base, SHALL be logged and refused with `InvalidParams` without installing any part of the request. Matching disk changes and completed IDE writes SHALL be coalesced before notification, and SHALL reach only connections with matching registrations.

A server chooses the folder it asks to have watched, and on Windows asking whether a folder on another computer exists contacts that computer and offers it the user's credentials. So the client SHALL judge each base by its text and its links before touching it, and SHALL refuse with `InvalidParams` one that leads to another computer, unless a workspace folder of that connection has been on the same share. A workspace folder that itself leads to another computer SHALL be left out of a string glob's folders without refusing the registration, and SHALL be logged as a warning once per connection, as SHALL one whose path cannot be read. Off Windows a mounted network folder counts as local, as it does for a project's own files (#7190).

#### Scenario: A server asks to watch a folder on another computer
- **WHEN** a registration's absolute glob or `baseUri` names a folder on a share no workspace folder has been on, or one reached through a link to it
- **THEN** the registration is refused with `InvalidParams`, and that computer is not contacted

#### Scenario: A server registers configuration files
- **WHEN** a server registers `**/pyproject.toml` and that file changes externally
- **THEN** the client sends a matching `FileEvent` in `workspace/didChangeWatchedFiles`
- **AND** unrelated connections receive nothing

#### Scenario: The IDE writes a file
- **WHEN** an IDE save or artefact generation completes
- **THEN** the write feeds the same registered-glob matcher directly, independently of editor reload watching

#### Scenario: A registration ends
- **WHEN** its id is unregistered or its connection drops
- **THEN** it produces no further file events


### Requirement: Server-provided linked editing ranges

The client SHALL declare `textDocument.linkedEditingRange` without dynamic registration, and SHALL ask
only a server whose `initialize` result offers `linkedEditingRangeProvider`. Requests SHALL carry the
document URI and caret position; replies SHALL expose `ranges` and optional `wordPattern`, or null. The
editor's opt-in and mirroring rules belong to code-editor.

#### Scenario: A server offers linked editing at initialize
- **WHEN** a server's `initialize` result includes `linkedEditingRangeProvider`
- **THEN** the client can request linked ranges at the caret's position
- **AND** a server that doesn't offer it is never asked


### Requirement: Failed initialize handshakes are visible

When an initialize handshake fails, the client SHALL log a giving-up Warning including the reason,
tear down the RPC connection, and retry if the transport supports reconnecting. Caller cancellation and direct client shutdown
SHALL remain ordinary shutdown logged at Debug. The one permitted silent stdio restart SHALL
retain its separate policy below.

#### Scenario: Initialize fails before the deadline
- **WHEN** a server receives initialize and replies with an error or closes the stream
- **THEN** the client logs the handshake failure at Warning with its reason
- **AND** tears down the RPC connection without becoming initialized

#### Scenario: The client stops during initialize
- **WHEN** the caller cancels startup or the client stops while initialize is pending
- **THEN** the attempt is recorded as Cancelled and logged at Debug without a failure Warning

### Requirement: One restart after a silent stdio initialize

The client SHALL restart a live stdio server at most once when initialize times out, only if the channel tap
confirms the request reached the channel and a read was waiting with no bytes returned. It SHALL record the
restart and process identities in the protocol inspector and show a localized status-bar notice naming the
server. A second unanswered handshake SHALL fail with a reason stating that it was tried twice.

#### Scenario: The replacement answers
- **WHEN** a live stdio server receives initialize but stays silent until the handshake deadline
- **AND** its replacement answers initialize
- **THEN** language features become available on the replacement connection
- **AND** the inspector and status bar report the restart

#### Scenario: Both processes stay silent
- **WHEN** both the original and replacement stay silent past their initialize deadlines
- **THEN** the connection fails with a reason saying it was tried twice
- **AND** no third process is launched

#### Scenario: Other startup failures
- **WHEN** a server exits, refuses initialize, returns partial bytes, never receives the write, or startup is cancelled
- **THEN** this automatic stdio restart does not apply


### Requirement: Configured initialization options

The client SHALL pass a registration's `initializationOptions` JSON unchanged in the initialize request.
It SHALL omit the member when the configuration is absent or null and preserve an explicitly configured empty object.

#### Scenario: A server needs language-specific startup settings

- **WHEN** a registration configures `initializationOptions` as `{"Language":"vb6"}`
- **THEN** initialize carries that object unchanged

#### Scenario: A registration has no startup settings

- **WHEN** `initializationOptions` is omitted or null
- **THEN** initialize has no `initializationOptions` member

### Requirement: User-requested server code actions

When the user opens Quick Fixes in the code window, from a menu, with the key or on the lightbulb, the client
SHALL request code actions with `context.only: ["quickfix"]`,
sending each capable claimant the range of its own first diagnostic under the caret and only
that claimant’s diagnostics there, including opaque data unchanged. Where a claimant has none under the caret, its nearest on
the caret's line SHALL stand in, with those that share a place with it. What another claimant or a compiler has reported there
SHALL make no difference to that (#8977). A claimant with none of its own on the line
SHALL NOT receive a Quick Fixes request. It SHALL group answers by server display name, show disabled
reasons without allowing selection, and declare literal, data, disabled and edit-resolution support,
including diagnostic data preservation. Distinct
server ids SHALL remain separate groups even when their display names match. It SHALL compute no fixes itself.

The client SHALL also offer Refactor and Source Actions in the code window context menu and Edit menu.
These SHALL request the selected range, or an empty range at the caret, from every capable claimant,
with only that claimant's overlapping diagnostics, possibly none. Refactor SHALL send
`context.only: ["refactor"]` and Source Actions `context.only: ["source"]`; each SHALL display its kind
and descendants, and actions without a kind that have no diagnostic associations. Answers SHALL be grouped by server
identity, as Quick Fixes are, showing server titles and disabled reasons. The declared literal kinds SHALL be
the LSP 3.17 base kinds, retaining resolve support for `edit`. HexIDE SHALL compute no refactorings itself.

#### Scenario: Extracting from a selection without a diagnostic

- **WHEN** the user opens Refactor with a selection and no overlapping diagnostic
- **THEN** every capable claimant receives that range and empty context diagnostics
- **AND** a selected lazy extract action resolves on its originating server and uses the checked workspace-edit path with one undo step per module

#### Scenario: Two servers diagnose the caret differently

- **WHEN** two capable claimants publish diagnostics with different ranges containing the caret
- **AND** the user opens Quick Fixes
- **THEN** each request carries that server’s own first diagnostic range and only its diagnostics
- **AND** a claimant without a diagnostic on the caret's line receives no request

#### Scenario: A compiler's error lies over the whole line

- **WHEN** VB6 has reported an error for the caret's line, and a server has a diagnostic elsewhere on that line
- **AND** the user opens Quick Fixes
- **THEN** the server is asked about its diagnostic, as without the error

#### Scenario: Selecting a lazy edit with a command

- **WHEN** the user selects an action from a server offering resolution
- **THEN** the action is resolved on that server before applying its workspace edit atomically, with one undo step per module and no edits to IDE-only lines
- **AND** pending changes to every edited module are flushed before its command runs
- **AND** only commands declared by that server are sent back; known rename and show-references client commands run through the shared lens handler, while other unlisted commands receive a localized refusal naming the command
- **AND** a refusal explains why and executes no command

#### Scenario: A rename action names a document using a different drive-letter case

- **WHEN** a rename client command supplies a URI and zero-based position
- **THEN** the URI comparer identifies the loaded document and HexIDE opens its existing rename flow at that position, including prepareRename before the prompt

#### Scenario: No applicable fix

- **WHEN** the user opens Quick Fixes where no server has one, or chooses an action without an edit or command
- **THEN** the client reports that no applicable fix was supplied

### Requirement: A lightbulb where a line has a quick fix

The code window SHALL show a lightbulb after the end of the caret's line while a server has a quick fix for that line, and only
then. It SHALL cover no code and move none. Where the window has no room behind the line, the bulb SHALL stand at the window's edge
in the row above, or else in the row below, where that row leaves the place free, and otherwise nowhere. A fix that its server
marked as disabled SHALL NOT count.

To know, the client SHALL ask by itself, within these limits:
- only once the caret has rested, in the window that has the keyboard focus and isn't read-only, on a line with a diagnostic from a
  server that offers code actions, and with diagnostics that belong to the text as it is;
- with `context.triggerKind: 2` and `context.only: ["quickfix"]`, and a server only about its own diagnostics, which it has
  published since the last change;
- one request at a time to each server: the next SHALL wait until that server has answered the last, a cancelled one included;
- not twice in a row about the same text and the same diagnostics, whatever the server publishes meanwhile, unless the server put the
  last question off, and no more than four times in a row about one place in the same text;
- it SHALL cancel the request and take the bulb away when the caret leaves the line or the text changes;
- in a window without the keyboard focus, where it doesn't ask, it SHALL take the bulb away when the line has no such diagnostic any more.

It SHALL only ever ask. Nothing SHALL be applied, resolved or run before somebody chooses a fix. A server that is slow, fails or
says nothing SHALL cost nothing: no message, no wait, and no other server's bulb.
`ShowQuickFixBulb`, on by default, SHALL turn off the bulb and these requests with it.

#### Scenario: The caret comes to rest on a line with a fix
- **WHEN** the caret rests on a line with a problem that a server has a quick fix for
- **THEN** a lightbulb stands after the end of that line
- **AND** a click on it opens the same list as the key does

#### Scenario: Stepping through the lines
- **WHEN** the caret moves on before it has rested
- **THEN** no request is sent for the lines it passed

#### Scenario: One server hangs
- **WHEN** two servers have a problem on the line, and one of them never answers
- **THEN** the other's fix still brings up the bulb

### Requirement: Quick fixes from the keyboard

Ctrl+., on macOS too, Alt+Enter and Quick Fixes in the Edit menu SHALL open the quick fixes at the caret as one list, with nothing to
open first. With more than one server, each one's name SHALL stand above its fixes and SHALL NOT be choosable. The list SHALL start at the first fix that
can be applied and that its server marked `isPreferred`, or else at the first that can be applied, so that Enter takes it. The mouse
SHALL choose an entry only by moving or by a click, since the list can open right under it (#8970). Esc SHALL
close it, and the keyboard focus SHALL be back in the code either way. Where nothing can be fixed, the list SHALL say so, and the
next key SHALL take that message away (#8899). The keys that opened the list SHALL choose nothing from it when they are pressed again
or held down, and SHALL leave the message where it is.

#### Scenario: The preferred fix is not the first
- **WHEN** a server sends three fixes and marks the second one preferred, and the user presses Ctrl+. and Enter
- **THEN** the second one is applied

#### Scenario: Alt+Enter is held down
- **WHEN** the user holds Alt+Enter down until the list is open, and lets go of Alt first
- **THEN** no fix is applied until Enter has been let go and pressed again

#### Scenario: The list opens under a resting mouse
- **WHEN** the user presses Ctrl+. and Enter, and the list opened with its second fix under the mouse, which nobody has moved
- **THEN** the first one is applied

#### Scenario: The user went on before the answer came

- **WHEN** the user presses Ctrl+., and types, moves the caret or goes to another control before the server has answered
- **THEN** no list opens

#### Scenario: The key again before the answer came

- **WHEN** the user presses Ctrl+. twice at one place before the server has answered
- **THEN** the server is asked once

#### Scenario: The key belongs to another command

- **WHEN** a keymap, a profile or a shortcut of the user's own gives one of these keys to another command
- **THEN** it stays with that command

### Requirement: Expand and shrink selection commands
The code window SHALL expose localized Expand Selection and Shrink Selection context-menu and
keymap commands, with no default shortcuts, enabled only for a document with an advertising
selection-range provider. Expand SHALL request the caret position, or both ends of a selection,
and select the smallest strictly enclosing server-returned range from either endpoint. Repeated
expansion SHALL climb the returned parent chain; Shrink SHALL restore the previous selection, including the original caret.
An edit or a caret or selection move outside these commands SHALL discard the chain. A response
made stale by such a change SHALL NOT alter the selection. HexIDE SHALL NOT compute language ranges.

#### Scenario: Climbing and returning
- **WHEN** Expand is invoked twice and Shrink once
- **THEN** the selection returns to the first enclosing range supplied by the server

#### Scenario: Editing invalidates the chain
- **WHEN** text changes or the user moves the caret after expanding
- **THEN** Shrink cannot restore the old chain and the next Expand requests fresh ranges

#### Scenario: No provider
- **WHEN** no claimant advertises selection ranges for the document
- **THEN** both commands are disabled

### Requirement: Selection range requests preserve backend chains
The client SHALL declare `textDocument.selectionRange` without dynamic registration and expose
`textDocument/selectionRange` requests for a document URI and positions. The registry SHALL route
these requests to the highest-priority claimant advertising `selectionRangeProvider`, accepting
both boolean and options advertisements. The client SHALL preserve the returned ranges and recursive
parents without computing enclosing ranges locally. Null replies and failed requests SHALL yield
empty arrays. The editor's Expand Selection and Shrink Selection commands SHALL use these ranges, and SHALL keep the enclosing chain so that Shrink Selection returns through it.

#### Scenario: A server supplies enclosing ranges
- **WHEN** a caller requests ranges at two selection endpoints from an offering server
- **THEN** both positions reach that server in order and its two parent chains are returned

#### Scenario: No server offers selection ranges
- **WHEN** no claimant advertises the provider
- **THEN** no selection range request is sent and the caller receives an empty array

### Requirement: Prepare rename before prompting
The client SHALL declare rename `prepareSupport: true` and `prepareSupportDefaultBehavior: 1`.
After the code window's own refusals and a document flush, it SHALL ask every opened claimant advertising
`renameProvider.prepareProvider: true` for `textDocument/prepareRename`. Any null or error answer SHALL
prevent the prompt, displaying the server's reason when supplied. The first participating claimant's
range or placeholder SHALL seed the prompt. Servers without preparation support and a reply of
`defaultBehavior: true` SHALL retain the existing word default.

#### Scenario: Server refuses preparation
- **WHEN** a preparation request returns null or an error
- **THEN** no rename input prompt opens
- **AND** a supplied server error message is shown

#### Scenario: Server supplies the name
- **WHEN** preparation returns a range or a range with a placeholder
- **THEN** the prompt starts with the placeholder or the document text in that range

#### Scenario: Preparation is unsupported
- **WHEN** no claimant advertises preparation
- **THEN** no preparation request is sent and the existing prompt behavior remains

### Requirement: Type hierarchy connection requests
The client SHALL advertise `textDocument.typeHierarchy` and gate prepare, subtypes and supertypes
requests on `typeHierarchyProvider`. Expansion SHALL send the originating server's item unchanged,
including opaque `data`. The IDE SHALL compute no type relationships itself.

#### Scenario: Expand a prepared item
- **WHEN** a user expands a type hierarchy group
- **THEN** its request returns the original item to the server that prepared it, including `data`

### Requirement: Type hierarchy tool
The IDE SHALL offer a provider-gated Type Hierarchy command after Call Hierarchy in the code context
menu and beside it in Edit. Each prepared item SHALL be a root with localized Subtypes and Supertypes
groups, each requested once on first expansion. Empty prepares and groups SHALL show an empty state;
failures SHALL identify their server. Activating a type SHALL navigate to its `selectionRange` in its
`uri`.

#### Scenario: Walk an interface's implementations
- **WHEN** the server prepares IShape and returns Circle and Square as subtypes and no supertypes
- **THEN** expanding Subtypes requests that level once and displays both classes
- **AND** expanding Supertypes displays an empty state
- **AND** each returned class offers its own independently lazy groups

#### Scenario: No provider or no type
- **WHEN** the document has no running type hierarchy provider
- **THEN** the command is disabled and no hierarchy request is sent
- **WHEN** a provider returns null or an empty prepare result
- **THEN** the pane displays its empty state

### Requirement: Call hierarchy connection requests
The connection client SHALL declare `textDocument.callHierarchy` and gate prepare, incoming and
outgoing call requests on `callHierarchyProvider`. It SHALL preserve server item data on expansion
and propagate errors to its caller. The registry SHALL ask every advertising claimant and retain the owning connection for each item.
The IDE SHALL offer a provider-gated Call Hierarchy command beside Find References and in the code
context menu, with a keymap entry and no default shortcut. Its reusable tool pane SHALL dock with
Immediate, switch between Calls To and Calls From, expand nodes lazily, show empty answers and
per-server errors, and navigate nodes and call sites on Enter or double-click. A rerun SHALL replace
the tree. All chrome SHALL be translated in every shipped pack.

#### Scenario: Expand a server item
- **WHEN** a caller requests incoming or outgoing calls for a prepared item
- **THEN** the connection sends that item, including opaque data, to its server
- **AND** returns the server's items and call-site ranges without computing relationships
#### Scenario: Inspect callers from the caret
- **WHEN** a user invokes Call Hierarchy in a document with an advertising server
- **THEN** the client prepares at the caret and replaces the reusable pane's roots with server answers
- **AND** opening a node requests only that node's calls in the selected direction from its owning server
- **AND** Enter or double-click navigates to the selected item or call-site range

### Requirement: Format Selection through the advertising server
The IDE SHALL offer Format Selection beside Format Document in the code editor context menu, enabled
only for a nonempty selection in an editable document with an open language session and a claimant
advertising `documentRangeFormattingProvider`. It SHALL declare `textDocument.rangeFormatting`, send
`textDocument/rangeFormatting` to exactly the highest-priority advertising claimant with the selected
UTF-16 range and Format Document's options, and apply returned edits through the same guarded path as
Format Document in one undo step. The command SHALL be localized in every shipped pack and have a
keymap entry with no default shortcut.

#### Scenario: A lower-priority server offers range formatting
- **WHEN** the highest-priority claimant offers only document formatting and another offers range formatting
- **THEN** Format Selection sends only the range formatter a request with the selection and configured Tab Width

#### Scenario: The formatter edits IDE-only lines
- **WHEN** a range formatting response attempts to rewrite the header or member attribute lines
- **THEN** those lines remain unchanged and accepted code edits form one undo step

### Requirement: Server questions display backend actions
The client SHALL declare `window.showMessage.messageActionItem` with additional property support and
answer `window/showMessageRequest` using an IDE message box owned by the main window. Its title SHALL
be the server's display name and its buttons SHALL be the server's actions. The box SHALL show the
message type's icon (Error, Warning, Information for Info and Log), using the IDE message box's icons.
Escape SHALL dismiss the box without choosing an action.
The first action button SHALL receive focus when the box opens, so Enter chooses that action.

#### Scenario: A question is answered or dismissed
- **WHEN** the user chooses an action
- **THEN** the client returns that original action item, including additional properties
- **WHEN** the user closes the box without choosing
- **THEN** the client returns `null`

#### Scenario: Message type and keyboard dismissal
- **WHEN** a server question is displayed
- **THEN** its icon represents the message type
- **WHEN** the user presses Escape
- **THEN** the box closes and the client returns `null`

#### Scenario: Enter answers a newly opened question
- **WHEN** a server question with actions opens and the user presses Enter without moving focus
- **THEN** the client returns the first action item and closes the box

### Requirement: Server questions queue without blocking the connection
Prompts SHALL queue one at a time across connections and wait while a program runs or another modal is
open. Other protocol messages SHALL continue flowing. Cancellation SHALL close or remove the prompt
and answer error -32800.

#### Scenario: Diagnostics arrive while a question waits
- **WHEN** a server sends a question and then publishes diagnostics before the user answers
- **THEN** the diagnostics are delivered while the question remains pending

#### Scenario: A cancelled question yields its queue position
- **WHEN** the server cancels an open or queued question
- **THEN** that question closes or leaves the queue and its response has error code -32800
- **AND** the next question may open when no program or other modal is active

### Requirement: Reference requests gather locations from offering servers
The client SHALL expose `textDocument/references` at a document URI and position, sending
`context.includeDeclaration: true` only to servers advertising `referencesProvider`. The registry
SHALL gather answers and deduplicate URI/range pairs. Null answers SHALL become empty arrays;
request failures SHALL be returned alongside successful locations, identified by server (#2907).

#### Scenario: Two servers return overlapping references
- **WHEN** two offering servers return the same declaration and different call locations
- **THEN** the registry returns the declaration once and both call locations

#### Scenario: References are not advertised
- **WHEN** a server omits `referencesProvider` or advertises false
- **THEN** the client sends no reference request to that server


### Requirement: Results panes share usable height and menu access keys
Every results pane opened beside Immediate, including Call Hierarchy, SHALL use the same six-row
target and persisted resizing policy as Find References, taking height only from the document area
above its 120 DIP floor. A sufficiently tall pane SHALL keep its existing proportion.
Call Hierarchy's Edit and code context entries SHALL use separate localized keys from its pane title,
with an access key in every Latin-script pack, preferring a letter unused in the respective menu.

#### Scenario: Call Hierarchy opens in a short window
- **WHEN** Call Hierarchy opens in a short window whose document area has reached its 120 DIP floor
- **THEN** its slot uses only spare document height and accepts fewer than six rows
- **AND** the resized proportions are saved as for a user resize

### Requirement: Find References presents navigable results
The code editor SHALL offer Find References on Shift+F12, its context menu and the Edit menu,
showing the shortcut. Results SHALL open at the bottom in the Immediate window's group.
When opened or brought forward to show results, the list SHALL target six rows, growing its
slot only from the document area's height as far as that area's minimum permits. The document minimum SHALL
be at least 120 DIP even without an explicit dock MinHeight. When space is insufficient, results SHALL
accept fewer than six rows and sibling tool proportions SHALL remain unchanged.
Layouts below the document minimum SHALL NOT be saved; previously saved collapsed document areas SHALL
regain their minimum on load. A sufficiently tall slot SHALL retain its exact proportion.
The target SHALL use the laid-out row height under the current font. Each show or activation with results
SHALL apply at most one posted adjustment; layout updates SHALL NOT synchronously change proportions or
re-arm adjustment in response to the resize itself. The resized proportions SHALL persist with the saved layout.
A new search SHALL replace the previous results; an older request completing later SHALL NOT overwrite it.
The list SHALL group locations by module in project order, show one-based line numbers and line text,
and highlight the supplied range. Enter on a focused result row or a double-click SHALL navigate through
EditorService.NavigateTo. Each result row SHALL expose an automation name containing its module,
one-based line number and line text, rather than the location record's string representation.
An empty answer SHALL show a localized no-references row. A failed server SHALL have an error row while
successful servers' locations remain visible. Callers SHALL be able to supply locations without a request.

#### Scenario: No running server offers references
- **WHEN** no running language server for the document offers `referencesProvider`
- **THEN** the pane SHALL show a localized row naming the document and explaining that no running server offers Find References
- **AND** no references request SHALL be sent, and the command SHALL remain enabled

#### Scenario: A provider finds no references
- **WHEN** a running server offers references and returns an empty answer
- **THEN** the pane SHALL show the existing localized no-references row

#### Scenario: A reference in another module
- **WHEN** the user presses Shift+F12 and selects a result from a second module
- **THEN** Enter opens that module at the returned position

#### Scenario: A server fails while another succeeds
- **WHEN** one server returns locations and another reports an error
- **THEN** the list contains both the locations and the failed server's error

#### Scenario: A caller already has the locations
- **WHEN** a caller fills the list from supplied locations
- **THEN** those locations replace the list and no references request is sent


#### Scenario: Results settle without a layout loop
- **WHEN** results open in a saved layout or after resetting the window layout
- **THEN** layout and render passes settle without an infinite layout loop
- **AND** at most one posted proportion adjustment occurs per show

### Requirement: Diagnostic metadata survives either inbound path
The client SHALL retain diagnostic tags 1 and 2 and related-information locations and messages
from both push notifications and pull replies. Unknown tags SHALL be ignored. A malformed
related-information entry SHALL be skipped without dropping the diagnostic or valid sibling entries.

#### Scenario: Metadata outlives the reply
- **WHEN** a push or pull diagnostic contains both tags and two valid related locations
- **THEN** both tags and locations remain readable after the reply document is disposed

#### Scenario: An invalid related entry accompanies an unknown tag
- **WHEN** a diagnostic includes tag 7 and a related entry with no location
- **THEN** that tag and entry are ignored while the diagnostic remains available

### Requirement: Opaque diagnostic data survives either inbound path
The client SHALL retain diagnostic `data` from push notifications and pull replies without interpreting
or changing its JSON token, including explicit null. It SHALL remain readable after the reply document
is disposed. An absent `data` member SHALL remain absent when the diagnostic is serialized (#453).

#### Scenario: A server attaches an opaque token
- **WHEN** a push or pull diagnostic carries an object, array, string, number, boolean or null as `data`
- **THEN** serializing the retained diagnostic preserves the token's JSON spelling after the reply is disposed

### Requirement: Pending diagnostics for carried files

`get_diagnostics` SHALL name an open carried file by its document URI in the pending note when a running
server claims it and the editor has received no diagnostics since it was opened or last edited (#6302).

#### Scenario: A claimed carried file awaits a report
- **GIVEN** a carried file opened in its editor with a running server that claims it
- **WHEN** `get_diagnostics` is called before the first report arrives
- **THEN** the pending note includes the file's URI
- **WHEN** even an empty report arrives for that URI
- **THEN** the file drops out of the pending note

#### Scenario: No running server claims the carried file
- **WHEN** `get_diagnostics` is called while a carried file is open without a running claimant
- **THEN** the pending note omits its URI

### Requirement: Diagnostic tags style text
The client SHALL advertise `publishDiagnostics.relatedInformation: true` and `tagSupport.valueSet: [1, 2]`.
Unnecessary ranges SHALL have faded text and deprecated ranges SHALL have strikethrough text in the editor
and diagnostics list messages. A Hint tagged Unnecessary SHALL have no editor squiggle (#5808).
All other diagnostics SHALL keep their existing severity squiggle.
The Diagnostics window SHALL NOT list or count a Hint tagged Unnecessary. `get_diagnostics` SHALL report it
with its tags and say that the window leaves it out (#5813).

#### Scenario: Both tags accompany a hint
- **WHEN** a Hint diagnostic has tags 1 and 2
- **THEN** its editor range is faded and struck through with no squiggle, and the Diagnostics window omits it
- **AND** `get_diagnostics` includes it with both tags and a note about the window

#### Scenario: Both tags accompany a warning
- **WHEN** a Warning diagnostic has tags 1 and 2
- **THEN** its list message is faded and struck through, and the warning still counts in the Diagnostics window

### Requirement: Related diagnostic locations are navigable
Diagnostic tooltips SHALL list each related location and message below the primary message. Locations
SHALL use the loaded member name or fall back to the URI, followed by a one-based line. Clicking a location
SHALL use the editor navigation service at its range start. The tooltip SHALL remain open while the pointer
moves from the editor onto its links.

#### Scenario: A diagnostic points into another module
- **WHEN** a tooltip contains a related location in a loaded module
- **THEN** its link names that module and line and opens it at the related range start when clicked
- **AND** an unresolved location uses its URI as the link label

### Requirement: Servers can request the editor tab size
The client SHALL declare `workspace.configuration` support and SHALL answer `workspace/configuration`
with one result per item in request order. Section `editor.tabSize` SHALL return the current editor
Tab Width as a number regardless of scope URI. Other sections SHALL resolve by dotted path in the
entry's optional raw JSON `settings` object. Empty or absent sections SHALL return the whole object;
missing paths SHALL return null. Scope URIs SHALL be accepted and ignored.
The entry and add-in registration SHALL carry these settings. Saving entries SHALL reload the file and apply
changed settings to that server only and send `workspace/didChangeConfiguration` with the object.
Settings SHALL be retained for a server that has not started yet or restarts.
The client SHALL notify running servers with `workspace/didChangeConfiguration` and empty settings
when Tab Width changes.

#### Scenario: A server requests known and unknown settings
- **WHEN** a server requests an unknown section followed by `editor.tabSize` and Tab Width is 2
- **THEN** the response is `[null, 2]`

#### Scenario: The user changes Tab Width
- **WHEN** Tab Width changes to 8 while a server is running
- **THEN** the client sends `workspace/didChangeConfiguration`
- **AND** a subsequent `editor.tabSize` request returns 8


### Requirement: Optional non-nullable protocol members are omitted when unset
The client SHALL omit unset optional members whose LSP types exclude null, using property-level
serialization rules. It SHALL preserve explicit values and members whose protocol types permit null.

#### Scenario: Default formatting options
- **WHEN** the client sends formatting options without a trailing-whitespace preference
- **THEN** `trimTrailingWhitespace` is absent from the options object

#### Scenario: Unadvertised folding capability
- **WHEN** the client initializes without a folding-range capability object
- **THEN** `foldingRange` is absent from the text-document capabilities

#### Scenario: Nullable initialize fields
- **WHEN** initialize has no process ID, root URI or workspace folders
- **THEN** those members may still carry explicit null

### Requirement: The IDE SHALL depend only on the language-service contract
Editor and view-model code SHALL obtain every language feature — diagnostics, hover, completion, document
symbols, folding, signature help, definition, document highlight, rename, formatting — through one
language-client interface, and SHALL NOT reference the transport, the RPC library, or any server assembly.

The point of the seam is that a replacement backend is a configuration concern rather than a refactor. That
only holds if nothing upstream of the interface knows what is behind it, so the constraint is on the
consumers as much as on the implementation.

Folds the editor makes itself to present a file's structure — the header, and attribute lines that describe
a member — SHALL NOT be obtained through that interface, and are not a language feature in this sense. They
describe the layout of the file format, which is the same whichever server is attached and present when none
is, and a fold that disappeared with the server would expose the text it exists to keep out of the way.

#### Scenario: Adding a feature that needs language data
- **WHEN** a view model needs language information
- **THEN** it calls the language-client interface
- **AND** it does not observe which server, transport, or protocol produced the answer

#### Scenario: Replacing the backend
- **WHEN** the language backend is replaced with a different implementation
- **THEN** no editor or view-model code changes

#### Scenario: No server is attached
- **WHEN** a form or class is opened with no language server running
- **THEN** its header is still folded, and the fold does not depend on any server's answer

### Requirement: Language features SHALL degrade rather than fail
Every language operation SHALL be best-effort: when no server is present, when the handshake failed, or when
a request errors, the operation SHALL return an empty or absent result and SHALL NOT throw to the caller or
tear down the connection. Rename error replies other than cancellations SHALL instead return the server's
message as a refusal, which the code window SHALL show. `-32803 RequestFailed` SHALL be logged at debug
without consuming the method's failure warning; other errors retain that warning.

Language intelligence is an enhancement, not a precondition for editing. A developer with no server
installed must still get a working editor, and a single malformed request must not take out the session.
This is what allows callers to invoke any operation at any time without first testing whether the service is
running.

#### Scenario: No language server is available
- **WHEN** the IDE starts and no language server can be located
- **THEN** the IDE runs normally with language features inert
- **AND** editing, saving and running are unaffected

#### Scenario: A request fails
- **WHEN** a language request fails or times out
- **THEN** the caller receives the empty or absent result, or a refusal message for a rename error
- **AND** the connection remains usable for subsequent requests

#### Scenario: The server never answers one request
- **WHEN** a language request reaches its 30-second local deadline
- **THEN** the client SHALL stop waiting locally, send cancellation best effort, and record `TimedOut`
- **AND** a language operation SHALL return its empty or absent result and warn once per method per connection
- **AND** subsequent requests on the same connection SHALL remain usable
- **AND** a shorter caller cancellation SHALL stop waiting sooner without spending the failure warning

#### Scenario: The server cancels a superseded request
- **WHEN** a language request receives error `-32801` (ContentModified) or `-32800` (RequestCancelled)
- **THEN** the client SHALL log it at debug as superseded, without warning that the feature failed
- **AND** a later genuine failure SHALL still receive the method's once-per-connection warning
- **AND** a superseded rename SHALL show no refusal dialog either

#### Scenario: The server declines a request with ServerCancelled
- **WHEN** a request reaches the request-failure logger with error `-32802` (ServerCancelled)
- **THEN** the client SHALL log it at debug without spending the method's once-per-connection warning
- **AND** a later genuine failure of that method SHALL still warn on the same connection
- **AND** document diagnostic retry rules SHALL remain unchanged, including no retry for `retriggerRequest: false`

#### Scenario: A server refuses a rename
- **WHEN** a server returns `-32803 RequestFailed` to a rename
- **THEN** the code window displays the server's message and applies no edits
- **AND** a later unexpected failure of rename can still produce its first warning

#### Scenario: The server exits unexpectedly
- **WHEN** the language server process exits while the IDE is running
- **THEN** the client reports itself as not running and language features go inert
- **AND** the IDE does not restart it automatically within the session

#### Scenario: The user restarts a stopped server
- **WHEN** the user restarts a stopped server in Language & Debug Servers
- **THEN** it starts with its loaded registration and is sent the open documents it claims
- **AND** the configuration file is not read again
- **AND** every other entry keeps running untouched
- **AND** the protocol inspector records that the user requested the restart

#### Scenario: The user restarts a running server
- **WHEN** the user restarts a running server
- **THEN** only that entry stops and starts, and its open documents are sent once to the new connection

### Requirement: Result shapes SHALL distinguish "empty" from "nothing to show"
Requests returning a collection SHALL return a non-null, possibly-empty collection. Requests returning a
single result or an optional collection SHALL return absent to mean "nothing to show".

Consumers rely on this split: they iterate collection results without a null check, and they treat absence
as a meaningful answer rather than an error. A reimplementation that returns absent for a collection would
break callers silently, so the convention is part of the contract rather than an implementation detail.

#### Scenario: Requesting symbols for a document with no declarations
- **WHEN** document symbols are requested for a document that declares nothing
- **THEN** an empty collection is returned rather than an absent result

#### Scenario: Requesting hover where nothing is defined
- **WHEN** hover is requested at a position with nothing to describe
- **THEN** an absent result is returned rather than an empty one

### Requirement: Hover content unions

The client SHALL accept hover contents as `MarkupContent`, a `MarkedString`, or `MarkedString[]`.
It SHALL preserve markup content's kind and value, normalize marked strings to Markdown (language-tagged
values as fenced code blocks), and join array parts with blank lines. Any supplied hover range SHALL
be preserved.

#### Scenario: A server replies with a legacy Markdown string
- **WHEN** a hover reply contains `{"contents":"answered"}`
- **THEN** the client returns Markdown content with value `answered` for the editor's tooltip

#### Scenario: A server replies with mixed marked strings
- **WHEN** hover contents is an array of Markdown strings and language-tagged values
- **THEN** the client returns their Markdown text and fenced code blocks separated by blank lines

### Requirement: Markdown hover presentation

The hover renderer SHALL own the ordered formats advertised by initialization, `markdown` then `plaintext`.
The editor SHALL render Markdown paragraphs, emphasis, inline code, lists, links and fenced code blocks.
List markers SHALL align with the first line of linked text across font families and sizes.
Code fences SHALL use the editor's font, with VB6 highlighting for `vb` and `vba` and no highlighting
for other languages. Plain text SHALL stay literal; normalized marked strings SHALL use this renderer.

#### Scenario: A server supplies a VBA signature
- **WHEN** a Markdown hover contains a `vba` fenced signature and a paragraph naming its module
- **THEN** the tip shows coloured code in the editor's font followed by the paragraph, with no fence characters

#### Scenario: A list item contains a link
- **WHEN** a Markdown hover contains a bulleted or numbered item holding a link
- **THEN** the marker and the link caption have text tops within one pixel

### Requirement: Hover headings and thematic breaks

ATX headings of levels one through six SHALL render as separate bold blocks without their markers.
Lines containing at least three matching hyphens, asterisks or underscores and otherwise only spaces
SHALL render as thin separators, separate from neighbouring blocks. Setext headings remain unsupported.

#### Scenario: A server supplies headings and thematic breaks
- **WHEN** a Markdown hover contains `### function ` followed by inline code and a standalone `---` line
- **THEN** the heading is bold without hash markers and the break is a thin separator
- **AND** neither block is joined to its neighbours

### Requirement: Hover dismissal while editing

Typing in the editor SHALL close its hover tip and cancel pending hover requests. Opening a completion
list or signature help SHALL do the same. Moving the pointer into the tip SHALL keep it open for links.

#### Scenario: Typing with a hover open
- **WHEN** the developer types a character while a hover tip is open
- **THEN** the tip closes

#### Scenario: An editing popup opens
- **WHEN** completion or signature help opens while a hover tip is open
- **THEN** the hover tip closes

### Requirement: Safe hover content

Raw HTML and diagnostic messages SHALL remain literal text. A click on an HTTP(S) link SHALL show its address and
ask before the browser opens it, as for a document link, because its label is the server's own. A file link SHALL open only a document the project already holds, and SHALL do nothing for any
other file, because a server's link is not the user choosing a file. Command links SHALL remain inert text.

#### Scenario: Untrusted hover content
- **WHEN** Markdown contains `<b>x</b>` and a command link
- **THEN** the HTML appears as those characters and the command cannot run

#### Scenario: Link activation
- **WHEN** the user clicks an HTTP(S) link in a hover
- **THEN** HexIDE shows its address and asks, and the browser opens it only on Yes
- **WHEN** the user clicks a file link in a hover
- **THEN** it opens in the project's own document
- **AND** nothing is followed merely from hovering

#### Scenario: A file link outside the project
- **WHEN** the user clicks a hover's file link to a file the project does not hold
- **THEN** nothing opens

### Requirement: Diagnostic hover messages

The editor SHALL show the messages of all diagnostic markers covering the hovered offset, including
sources when supplied, combined with any quick info for that position. Diagnostic tips SHALL be available
in every personality, including Classic, even when Auto Quick Info is disabled. Marker ranges SHALL
include their start and exclude their end, including ranges widened for zero-width diagnostics.

#### Scenario: Quick info arrives after the diagnostic tip opens
- **WHEN** a diagnostic tip is already open and the server returns quick info for that position
- **THEN** the displayed tip content updates to show the diagnostic messages first, followed by the quick info

#### Scenario: Overlapping diagnostics and quick info
- **WHEN** the pointer dwells over overlapping diagnostic markers and quick info is available
- **THEN** the tooltip shows every matching message, its source when supplied, and the quick info

#### Scenario: Diagnostic without quick info
- **WHEN** the pointer dwells over a diagnostic with no quick info or with Auto Quick Info disabled
- **THEN** the tooltip still shows the diagnostic message

### Requirement: Documents SHALL be synchronized in full
The client SHALL send the entire document text on open and on every change, rather than a delta, and SHALL
notify the server when a document closes. Each change SHALL carry a version later than the last message about
that document, the open included.

Full synchronization removes an entire class of desynchronization bug — a dropped or misapplied delta
leaving the server's copy silently diverged from the editor's — at a cost that is negligible for source
files of the size VB6 projects contain.

This is deliberate for servers declaring either Full or Incremental synchronization: each change SHALL
contain one event with the whole new text and no range. A server declaring None SHALL receive no changes.
LSP permits full-document changes whatever sync kind the server advertises. Incremental sync is deferred
until a server needs it to justify the desynchronization risk (hexide-io/HexIDE#282).

The version is the server's only way to order what it receives, and a server may discard a change that is not
later than what it holds. The open counts: a first change that repeated the open's version was lost to such a
server (hexide-io/HexIDE#470).

A change made while a server is still starting SHALL NOT be lost. That server SHALL be opened on the document once,
before any change to it, with the text as it stands when the open is sent. Starting a server takes long enough to
type in, and an edit dropped in that window left the server analysing the text from before it until the next
edit (hexide-io/HexIDE#719).

A document SHALL be one document to a server however many editors hold its name. Its first holder SHALL open
it, every holder SHALL draw its versions from one sequence, and its last holder SHALL close it. Two windows over one
file kept two version counts, so a server discarded whichever was behind, and either window's close closed the
document for both (hexide-io/HexIDE#721).

The project SHALL retain a dirty code document after its last window closes, flushing pending edits and
keeping the shared version sequence. Save, discard/reload or removal SHALL release that project holder.
Reopening SHALL join the same document without a second open or version reset. A server starting later
SHALL receive the retained project text in its open (#3064). Closing a window SHALL NOT add a save prompt.

#### Scenario: Closing and reopening a dirty code window
- **WHEN** a code window closes with unsaved edits
- **THEN** the server document remains open with those edits
- **AND** reopening reuses its open and version sequence
- **AND** saving while its window is closed announces the current text and save before closing it

#### Scenario: Editing a document
- **WHEN** the developer edits an open document
- **THEN** the complete new text is sent with a version that increases

#### Scenario: The first change after an open
- **WHEN** a document has been opened and is then changed for the first time, by an edit or by a save that
  sends its text
- **THEN** the change carries a later version than the open did

#### Scenario: An edit while a server is starting
- **WHEN** a document is edited, or saved, while a server it is opened to is still starting
- **THEN** that server is opened on the document once, before any change to it, with the text as edited
- **AND** every later message about the document carries a later version than the one before

#### Scenario: Two editors holding one name
- **WHEN** a second editor opens a document whose name another editor already holds, and either then edits it
- **THEN** the server has been opened on the document once, and every change carries a later version than the one
  before, whichever editor it came from
- **AND** closing one editor leaves the document open for the other, and closing the last clean editor closes it

#### Scenario: A debounced change overtaken by a flush
- **WHEN** a change arrives with a version no later than the one the client already tracks
- **THEN** it is not sent to the server
- **AND** the newer tracked text and version are kept for reconnect replay

#### Scenario: Closing a document
- **WHEN** a document is closed
- **THEN** the server is notified, so it can release any state held for that document

### Requirement: A request about a document SHALL follow its open

A request about a document SHALL reach a server only after that server has been sent the document's
`didOpen`, as LSP requires. A request made while that open is still to come SHALL wait for it and SHALL still
be answered. One server still starting SHALL NOT hold up another server's answers (hexide-io/HexIDE#2909).

#### Scenario: Asked during a server's project import
- **WHEN** the code window asks for folds and semantic tokens while its server's project import is outstanding
- **THEN** the server is sent the document's open before either request, and both are answered

#### Scenario: Asked while a second server starts
- **WHEN** two servers claim a document and the code window asks about it while the second is still starting
- **THEN** the first server is sent the document's open before the requests, and answers them without waiting
  for the second

#### Scenario: Asked during a restart
- **WHEN** the workspace moves and a document already open is asked about while its server starts again
- **THEN** the restarted server is sent the document's open before the requests

#### Scenario: Asked during the client's own reconnect replay
- **WHEN** a client reconnects with several tracked documents and a request is made before its document is replayed
- **THEN** the request waits until that document's `didOpen` has been written on the new connection
- **AND** an open reserved but not yet written does not release the request

### Requirement: Diagnostics SHALL be pushed through a single channel from more than one source
The client SHALL expose one diagnostics channel that carries both server-published diagnostics and
diagnostics injected by the IDE, and SHALL raise on it rather than requiring a consumer to poll.

How the client OBTAINS diagnostics from a server is a separate question from how it DELIVERS them onward,
and the two SHALL NOT be conflated. A server may publish unbidden or may require the client to ask; either
way what reaches the channel SHALL be indistinguishable, so that no consumer of the channel — the marker
pipeline, the editor, or anything later — can tell which model the server on the other end uses.

Every diagnostic SHALL carry the identity of the source that published it, and a source's publication for a
document SHALL replace only what that source last published for it. What the channel raises SHALL remain a
single whole-document set — everything every source currently claims about that document — so that no
consumer has to reason about who published what. An empty set from a source SHALL clear that source's
diagnostics for the document, and SHALL NOT clear another source's.

A source SHALL additionally be able to withdraw everything it has published, across every document. That
withdrawal SHALL be scoped by what the source actually published rather than by a list of documents the
caller supplies, because the two disagree exactly when it matters: a document renamed since that source
last spoke is absent from such a list and still carries its marks.

The IDE has a second source of truth: compiling with the real VB6 toolchain produces errors the syntactic
server cannot know about, and more than one language server may claim one document. Feeding all of them
through one channel means the marker pipeline, the editor, and any future consumer handle them identically
and cannot disagree about which errors are current. Ownership is what keeps that from also meaning the last
publisher wins — without it, a build expiring its own previous errors deletes what a server published for
the same document, and two servers on one document erase each other.

#### Scenario: The server reports a syntax error
- **WHEN** the server publishes diagnostics for a document
- **THEN** they are raised on the diagnostics channel and rendered in the editor

#### Scenario: The compiler reports an error the server cannot see
- **WHEN** the IDE compiles with the real VB6 toolchain and that compiler reports errors
- **THEN** those errors are injected into the same diagnostics channel and rendered the same way
- **AND** they appear alongside anything a server has published for the same document

#### Scenario: Errors are resolved
- **WHEN** a source of diagnostics reports an empty set for a document
- **THEN** that source's diagnostics for the document are cleared
- **AND** what other sources have published for it remains

#### Scenario: A build that the compiler had nothing to say about
- **WHEN** a build succeeds and expires the errors of the build before it
- **THEN** the diagnostics a language server published for those documents are still present

#### Scenario: Two servers claiming one document
- **WHEN** each publishes diagnostics for that document
- **THEN** both sets are current, and neither replaces the other

#### Scenario: A server that answers only when asked
- **WHEN** a server delivers its diagnostics by answering requests rather than by publishing
- **THEN** what reaches the channel is the same shape, under the same source identity, as if it had published

### Requirement: The language server SHALL run outside the IDE process
The client SHALL communicate with the server across a process boundary over a duplex byte stream, and SHALL
NOT load the server into the IDE process.

Two things follow from the boundary, and both are the reason for it. A server that crashes or hangs takes
nothing with it. And because nothing is linked, the licence of the backend is its own concern — an external
backend under any licence can sit behind the seam without affecting the IDE's own terms.

#### Scenario: The server crashes
- **WHEN** the language server process terminates abnormally
- **THEN** the IDE remains running and responsive

#### Scenario: Hosting a differently-licensed backend
- **WHEN** the backend behind the seam is an external implementation under a different licence
- **THEN** the IDE's own licensing is unaffected, because it links nothing across the boundary

### Requirement: The language client SHALL start and stop with the desktop session
The client SHALL be started when the desktop IDE starts and stopped when it shuts down, requesting an
orderly server shutdown before terminating the process. Desktop shutdown SHALL first confirm unsaved work,
then cancel shutdown while awaiting client stop for at most seven seconds, dispose the file watcher before
the stop, flush logging afterwards, and retry shutdown. Repeated requests during the stop SHALL remain
cancelled. A failed or timed-out stop SHALL be logged and SHALL NOT prevent exit. A forced close SHALL
skip the save prompt but SHALL still await the bounded stop. The shutdown request SHALL have a two-second
deadline, and the client SHALL attempt `exit` whether shutdown answers, fails or times out, but only
after `initialize` has been answered. An externally owned pipe server SHALL receive neither message;
teardown SHALL close only its connection. On Windows, a launched pipe server SHALL get two seconds to
exit before its remaining process tree is killed, including during bring-up. Windows stdio SHALL allow
two seconds for orderly exit, then kill the remaining process tree and wait up to two seconds for termination
before disposing the process handle. On Linux and macOS, both launched transports SHALL use a two-second
disposal deadline, allowing 1.5 seconds for orderly exit and only the remaining time for reaping after a
kill. Guard cleanup SHALL count against that deadline. Both messages SHALL omit the `params` member.
The process exit code SHALL remain observable in the conversation during client stop,
except for a timeout termination after a successful `shutdown` answer and a sent `exit`: that end SHALL
be recorded once as a stop with the elapsed grace period, without a fault or killed-process exit code.
Natural non-zero exits and kills without a successful shutdown SHALL retain their exit code and fault.
After a successfully sent `exit`, an owned stdio or TCP connection SHALL end its send side and wait
at most one second for server output to end before disposing RPC, then disposing the transport.
The client SHALL skip this wait if sending `exit` times out, half-close is unsupported, or the server
is externally owned. Each byte-stream connection SHALL use its own read-buffer pool, whose owners
return each array at most once even when read-loop completion races handler disposal (#4484).
The registry SHALL stop its servers concurrently, so their stop waits overlap.
After sending `shutdown`, the client SHALL send no request or notification but `exit` on that connection.
Pending workspace-folder updates, project imports and cancellations SHALL be dropped for the old
connection rather than queued for it. Replies to the server's own requests SHALL still be sent. When a connection ends, its unanswered requests SHALL be recorded as Abandoned.

Both process-owning transports SHALL retain the process exit handler until disposal has recorded the
end, and SHALL record it once. During deliberate disposal, they SHALL log a natural exit code at information
level with the server identity and SHALL log a timeout kill separately. Deliberate disposal SHALL NOT
raise the transport's unexpected-close event.

On Windows, each stdio or launched pipe server SHALL be assigned immediately after launch to
`ChildProcessJob`, whose kill-on-close job ends assigned processes and descendants created after
assignment when the IDE ends, including without managed shutdown. Assignment failure SHALL fail
the connection and clean up the launched process, except that a stdio process already exited when
assignment fails SHALL retain its stderr and exit-code reporting and SHALL NOT be reported as failing
to start (#2752). Externally owned pipe servers SHALL NOT be
assigned. Descendants created before assignment are not covered, since `Process.Start` cannot
start suspended.

On Linux and macOS, stdio and launched pipe servers SHALL run under `HexIDE.LspGuard`, which
SHALL create its own process group before starting the server with inherited stdin, stdout and stderr.
Every 500 ms the guard SHALL check whether its parent has changed. On reparenting it SHALL send
SIGTERM to its group after leaving it, poll for the group to disappear and send SIGKILL if it remains
after 500 ms. If leaving the group fails, it SHALL still terminate the group within that cleanup budget.
When the server exits on its own, it SHALL perform the same group cleanup, preserving the server's exit
code when it can leave the group. An empty group SHALL end cleanup immediately.
After the normal transport grace period, a remaining guard SHALL be
terminated with its group. Externally owned servers SHALL NOT be guarded. Descendants that leave
the group are outside this guarantee.

An orphaned server process outliving the IDE would hold file handles and consume memory with nothing to
serve. Asking first and terminating second means a well-behaved server exits cleanly while a wedged one
still goes away.

#### Scenario: Desktop exit waits for graceful stop
- **WHEN** the desktop exits after save confirmation or a forced close
- **THEN** the first shutdown request is cancelled while the client stops
- **AND** a server that answers within the exit bound receives `shutdown` and `exit` before the retry
- **AND** logging is flushed before the retry

#### Scenario: Desktop exit outlasts the stop bound
- **WHEN** client stop has not completed within seven seconds
- **THEN** the failure is logged, logging is flushed, and desktop shutdown is retried

#### Scenario: Save-on-exit is cancelled
- **WHEN** the user cancels the save-on-exit prompt
- **THEN** the file watcher and language servers remain running

### Requirement: The desktop IDE SHALL let Windows end the session, and stop its servers when it does
On Windows, the IDE SHALL answer `WM_QUERYENDSESSION` itself, ahead of the desktop shutdown request, so that the
exit-stop cancel is not a veto (#4646). It SHALL allow the query at once when nothing is unsaved or the end is
forced (`ENDSESSION_CRITICAL`), and SHALL NOT start stopping or exiting on the query alone. With unsaved work it
SHALL refuse the query with a block reason naming the project, then show the save-on-exit prompt; the prompt SHALL
NOT be held open inside the query. On `WM_ENDSESSION` with the session ending, it SHALL stop the language client
and the external debugger before returning, waiting at most 4.5 seconds in a nested dispatcher frame, then exit
through the desktop shutdown without a second stop or prompt, keeping any unsaved work's recovery backup. On
`WM_ENDSESSION` with the session continuing, it SHALL clear the block reason and do nothing else. If the hook can't
be installed, the IDE SHALL log it and allow the query when nothing is unsaved. The stop covers the servers still
running when `WM_ENDSESSION` arrives: Windows ends a launched console-subsystem server through its own console at a
real sign-out, and may do so before the stop sends anything (#4666).

#### Scenario: Sign-out with nothing unsaved
- **WHEN** Windows asks whether the session may end and nothing is unsaved
- **THEN** the IDE allows it at once, and its servers keep running
- **AND WHEN** `WM_ENDSESSION` then says the session is ending
- **THEN** each server still running receives `shutdown` and `exit` before the message returns, within 4.5 seconds

#### Scenario: Sign-out with unsaved work
- **WHEN** Windows asks whether the session may end and a project has unsaved work
- **THEN** the IDE refuses with a reason naming the project, and shows the save prompt after replying
- **AND** an edit to the project file's own text, a carried file or a source in a container is unsaved work too

#### Scenario: Another app keeps the session
- **WHEN** the IDE allowed the query and `WM_ENDSESSION` says the session continues
- **THEN** the IDE keeps running with its servers, and any block reason is cleared

#### Scenario: First save races the project-change debounce
- **WHEN** the first save moves the workspace root while the old server is awaiting shutdown
- **THEN** the old server receives only `exit` after `shutdown`
- **AND** the replacement receives the current workspace folders in `initialize` and the project import

#### Scenario: The server asks something before it answers shutdown
- **WHEN** a server sends a request after receiving `shutdown` and before answering it
- **THEN** the client replies to it, and then sends `exit`

#### Scenario: A request outlives its connection
- **WHEN** a connection ends with an unanswered project import
- **THEN** the protocol inspector records that request as Abandoned

#### Scenario: A launched pipe server exits during disposal
- **WHEN** a launched pipe server exits during its disposal grace period
- **THEN** the conversation contains its numeric exit code once
- **AND** an information log names the server and its exit code
- **AND** no unexpected-close event is raised

#### Scenario: The Windows IDE is killed without shutdown
- **GIVEN** a launched stdio or pipe server has been assigned to the job and then spawned a child
- **WHEN** the IDE process is killed without disposing the transport
- **THEN** the OS ends both the server and its child by closing the IDE's job handle

#### Scenario: The Unix IDE is killed without shutdown
- **GIVEN** a launched stdio or pipe server and its child remain in the guard's process group
- **WHEN** the IDE is killed without disposing the transport
- **THEN** the guard detects reparenting and terminates the group, escalating after at most 500 ms

#### Scenario: Shutting down the IDE
- **WHEN** the IDE shuts down
- **THEN** an initialized server owned by HexIDE is asked to shut down and its process is ended
- **AND** an externally owned pipe server is left running

#### Scenario: A Unix server exits cleanly with a child still running
- **GIVEN** a launched server has spawned a child in the guard's process group
- **WHEN** the server exits on its own
- **THEN** the guard sends SIGTERM to the group and SIGKILL if it remains after 500 ms
- **AND** a child that ignores SIGTERM is ended, and the guard preserves the server's exit code

#### Scenario: A server never answers shutdown
- **WHEN** the server receives `shutdown` but never answers it
- **THEN** the client stops waiting after two seconds and attempts `exit`
- **AND** it disposes the connection and transport, killing any remaining child with a bounded exit wait

#### Scenario: A stdio server handles exit cleanly
- **WHEN** the server and guard finish within the orderly-exit grace period after `shutdown` and `exit`
- **THEN** it is allowed to terminate without being killed
- **AND** its exit code is recorded in the conversation

#### Scenario: A stdio wrapper ignores exit
- **WHEN** a launched stdio server remains alive after the exit grace period
- **THEN** its process tree is killed, including its server child
- **AND** a kill after a successful shutdown answer and sent exit is recorded as a stop without a fault
- **AND** otherwise the observed exit code is recorded before transport disposal finishes

### Requirement: Named-pipe process notices survive startup races

A launched named-pipe transport SHALL attach its exit handler before enabling process exit events.
It SHALL replay the current connect attempt's notices and unexpected-close event to late subscribers.

#### Scenario: A pipe server exits before observation continues

- **WHEN** the launched child exits immediately, before startup observation continues
- **THEN** the transport reports its exit code before unexpected closure
- **AND** subscribers attached after the failed connect receive the recorded notices and closure

### Requirement: Message types SHALL be registered for ahead-of-time serialization
Every message type crossing the boundary SHALL be registered with the serializer's generated context, and
call sites SHALL NOT pass anonymously-typed payloads.

Under ahead-of-time compilation there is no reflection metadata to fall back on, so an unregistered type does
not raise an error — it serializes to nothing and the request fails silently at runtime. Registration is
therefore a correctness requirement, not an optimization.

#### Scenario: Adding a message type
- **WHEN** a new message type is added to the protocol surface
- **THEN** it is registered with the generated serialization context in the same change

#### Scenario: Sending a request with no parameters
- **WHEN** a request or notification carries no parameters
- **THEN** a declared empty-parameters type is sent rather than an anonymous object

### Requirement: The set of language servers SHALL be configuration, not code
The IDE SHALL build its set of language servers from a declarative configuration, and SHALL include the
server it ships as an ordinary entry in that set rather than as a special case beside it.

An entry SHALL carry a stable identifier, a display name, the file extensions it claims, the language
identifier it wants documents tagged with, how it is reached, and whether it is enabled. The identifier is
what everything else refers to the server by — a server identified only by its position in a list cannot be
named in a setting, quoted in a message, or remembered across restarts.

Shipping the bundled server as an entry is the requirement, not an implementation convenience. This
capability's Purpose states that the backend can be replaced without touching the editor; a backend
special-cased in code is abstracted but not replaceable, and the difference is only visible when someone
tries to replace it.

#### Scenario: A user attaches a server the IDE has never heard of
- **WHEN** a configuration entry names a server, the languages it claims, and how to reach it
- **THEN** documents of those languages are offered to it, with no rebuild and no code change

#### Scenario: The bundled server is replaced
- **WHEN** a user entry carries the same identifier as the bundled server
- **THEN** the user's entry is used in its place

#### Scenario: The bundled server is switched off
- **WHEN** an entry is marked as not enabled
- **THEN** no client is created for it, and it claims nothing

### Requirement: Configuration SHALL layer over compiled-in defaults
Default entries SHALL be contributed in code and user configuration SHALL be merged over them by identifier.
Removing the user configuration SHALL restore the defaults. A complete user entry with a default's identifier
SHALL replace it wholesale, inheriting no fields. Only
a user entry omitting required fields SHALL inherit fields it does not write and replace fields it writes,
including whole objects and arrays. An explicit JSON null SHALL clear the inherited field. Layering SHALL NOT mutate the contributed default or rewrite the file (#1209).

Layering rather than replacement is what makes the previous requirement safe. The bundled server can be a
row a user may break precisely because the row itself is not stored in the file they edit: an improvement to
a default reaches an existing user, and a user who renders their own configuration unusable recovers by
deleting a file rather than by reinstalling.

A default entry whose server cannot be located SHALL be omitted rather than contributed in a broken state.

#### Scenario: A complete entry replaces the bundled server
- **WHEN** a user entry names the bundled server and supplies all required fields
- **THEN** no optional fields are inherited, including the bundled priority

#### Scenario: A user adjusts the bundled server
- **WHEN** a user entry names the bundled server and writes only `trace` and `priority`
- **THEN** those fields change and the resolved command and claimed extensions remain inherited

#### Scenario: A user has no configuration
- **WHEN** no user configuration is present
- **THEN** the defaults apply and language features work as shipped

#### Scenario: A user removes their configuration
- **WHEN** the user configuration is deleted
- **THEN** the defaults apply again on the next start

### Requirement: An add-in SHALL be able to contribute a server, which the configuration outranks
An add-in SHALL be able to contribute a language server while the IDE runs, described as an entry of the
configuration file is, and the IDE SHALL check it as it checks one, launch it, route documents to it and list it as
it does a configured server. The Language Servers window SHALL name the add-in that contributed it. An identifier the
configuration already names, enabled or not, SHALL keep its configured entry; the contribution SHALL NOT be added, and
a configuration problem SHALL say so.

A contribution is a registration, not a client of the add-in's own (#457, #2760). The connection stays the IDE's,
so what the IDE builds around its connections — the Protocol Inspector's capture, the problem reports, restart and
crash handling — holds for a contributed server too. The configuration outranks a contribution for the same reason
it outranks a default: what a user wrote is what runs.

An add-in may register after documents are open — one whose first run waited for consent initialises after the
window opens — so the documents already open that a contributed server claims SHALL be opened on it, which starts it
as the first document it claims would. Withdrawing the contribution SHALL stop the server and remove its row, and its
workspace artefact SHALL not be generated again from the moment the withdrawal begins, its stop included. What it
reported, its diagnostics and its configuration problems, SHALL be withdrawn with it, and nothing it says after SHALL be
kept: a server contributed again under its identifier while the old one is still stopping keeps what it reports, and an
artefact restart asked for the old server SHALL NOT restart the new one.

#### Scenario: An add-in contributes a server after documents are open
- **WHEN** an add-in contributes a server for a language whose documents are already open
- **THEN** the server starts and is opened on those documents, and its row names the add-in

#### Scenario: The configuration names the identifier already
- **WHEN** an add-in contributes a server under an identifier the configuration names
- **THEN** the configured entry is kept, the contribution is not added, and a configuration problem says why

#### Scenario: A contributed entry fails the checks
- **WHEN** a contributed entry fails a check a configured entry would fail
- **THEN** it is not added, and the failure is a configuration problem as a configured entry's would be

#### Scenario: The add-in withdraws its server
- **WHEN** the add-in disposes the handle its registration returned
- **THEN** the server is stopped, what it reported about each document is withdrawn, and its row goes
- **AND** a later change to the project writes nothing for it

#### Scenario: The add-in contributes its server again before the old one has stopped
- **WHEN** the add-in withdraws its server and contributes one under the same identifier while the old one stops
- **THEN** what the new server reports, its diagnostics and its configuration problems, is kept when the old one's stop
  completes

### Requirement: A contributed server SHALL be gated before it launches
A contributed server MAY carry a gate the IDE SHALL run before it starts the server's process, every time it starts
it. The start SHALL wait for the gate, with the start's own cancellation, and a gate that fails SHALL fail the start
as a launch that fails does, with its reason on the server's row. Withdrawing the contribution SHALL cancel a gate
that is running. A start that is cancelled SHALL leave the server not started, so the next document it claims starts
it again, rather than failed. No open of another server's documents SHALL wait for the gate, a restart after the
workspace moves included. The start SHALL wait for the gate no longer than a limit the add-in names, a minute unless it
names one, and a limit that is not positive, or is longer than the longest a timer waits (just under 50 days), SHALL be
refused when the server is registered. A gate still running at its limit SHALL fail the start, whether or not it heeds
its cancellation, with a reason on the row that names the add-in, and its cancellation SHALL be requested; a gate that
fails on its own before then, a time-out of its own included, SHALL be reported in its own words. A gate past its limit
goes on until it heeds the cancellation or ends, and a failure it ends with SHALL be logged. A server whose start
failed this way is not started again in that session, as with any failed launch.

A server starts lazily, on the first document it claims, so a notification that a project loaded is not a moment
before the launch: the two happen in either order. Anything a server must find when it starts needs a gate, not a
notification. A gate takes as long as the add-in takes, which can be as long as a person takes, so it holds only its
own server's start.

#### Scenario: The gate runs first
- **WHEN** a document starts a contributed server that carries a gate
- **THEN** nothing is launched until the gate completes

#### Scenario: The gate fails
- **WHEN** the gate fails
- **THEN** no process is started, the server is failed, and its row says why

#### Scenario: The gate never finishes
- **WHEN** the gate is still running when its limit is reached
- **THEN** no process is started, the server is failed, its row names the add-in that held it, and the gate is told
  to stop

#### Scenario: The add-in withdraws its server while the gate waits
- **WHEN** the add-in disposes its handle while the gate is running
- **THEN** the gate is cancelled, no process is started, and the withdrawal completes

#### Scenario: The open waiting for the gate is cancelled
- **WHEN** the open that is starting a contributed server is cancelled while the gate runs
- **THEN** the server is not started, and the next document it claims starts it

#### Scenario: The workspace moves while the gate holds the restart
- **WHEN** the workspace moves and a contributed server's gate holds its restart
- **THEN** the opens of other documents complete, and the server is opened on its documents once the gate completes

### Requirement: An add-in SHALL be told each time its server starts
A contribution MAY carry a step the IDE SHALL run after each start's `initialize` handshake, once `initialized` is
sent: the first start, a restart after the workspace moves, and a reconnect. The step SHALL be given the connection,
SHALL NOT hold the start, and SHALL run on the thread pool, never on the thread that opened the document, which is the
UI thread when the code window opens it.

Each start is a new server process with no memory of the last, so a handshake of the add-in's own with its server has
to follow every one of them. Polling whether the server runs would race the documents the start sends.

#### Scenario: The server restarts
- **WHEN** the workspace moves and the contributed server is started again
- **THEN** the add-in's step runs again, over the new connection

### Requirement: A contributed server's own messages SHALL pass through the IDE's connection
A contribution MAY name a message prefix of its own, and the methods under it that the server calls on the client.
The add-in SHALL be able to send requests and notifications under its prefix over the IDE's connection, and SHALL
answer the methods it claimed. The IDE SHALL NOT interpret either, and SHALL capture them as it captures any message.
A prefix in a namespace the protocol itself uses SHALL be refused, as SHALL a send or a claim outside the
registration's prefix. The methods claimed SHALL be the ones the registration named when it was made. A method the
server calls that nothing claims SHALL be answered as an unknown method is. An answer that fails SHALL be an error
carrying its message only. A request of the add-in's SHALL wait for its answer as long as the add-in says, and the
IDE's own request timeout when it says nothing.

The prefix is what keeps the channel the add-in's. Without it an add-in could speak for the IDE's own client, or
answer a protocol method in its place, and the IDE's model of the connection would no longer be the connection.

#### Scenario: The add-in asks its server something of its own
- **WHEN** the add-in sends a request under its prefix
- **THEN** the server receives it as sent, the add-in receives the server's result as sent, and both are captured

#### Scenario: The server asks the add-in
- **WHEN** the server calls a method the add-in claimed
- **THEN** the add-in's answer is the reply

#### Scenario: The server calls a method nobody claimed
- **WHEN** the server calls a method under the prefix that the add-in did not claim
- **THEN** the reply is *Method not found*

#### Scenario: The add-in's answer fails
- **WHEN** the add-in's answer to a method it claimed throws
- **THEN** the reply is an error with the failure's message, and no type, stack or path of the add-in's

#### Scenario: A request that waits on a person
- **WHEN** the add-in sends a request with no time limit, such as one that runs a program that shows a dialog
- **THEN** it waits for the server's answer however long that takes

#### Scenario: An add-in names the protocol's namespace
- **WHEN** a contribution's prefix is in a namespace the protocol uses, or it claims or sends a method outside its prefix
- **THEN** it is refused

### Requirement: A contributed server's command claims SHALL be checked at registration
A contribution MAY register a command prefix and client-side handlers. The prefix SHALL be a nonempty name
followed by `.`, without whitespace. Prefixes under `editor.`, `vscode.` or `hexide.` SHALL be refused,
case-insensitively. Commands SHALL be below the exact, case-sensitive prefix; claims without a prefix SHALL be
refused. Registration SHALL copy claims before checking them and install that copy on each client it creates,
independently of other servers.

The client SHALL route offered actions and lenses to their producing connection, sending declared commands
to the server before considering an add-in claim. Otherwise a claimed handler SHALL run on the thread pool
with the original arguments and cancellation on contribution removal or client stop. Core client commands
SHALL retain precedence. Vendor commands SHALL use the producing connection
without core compatibility handlers (#4259). Handler failures SHALL be logged in full but displayed with their message only.

A connection SHALL expose checked edit application only while its claimed handler task remains incomplete.
It SHALL share the server edit applier and command-window tracking, using the snapshot at handler start
for unversioned edits. Completion, removal and client stop SHALL close this window. Accepted edits SHALL
mark buffers modified, use one undo step per document and display localized server and command-title
attribution. Stale or protected targets SHALL refuse the whole edit.

#### Scenario: A contribution claims a reserved command namespace
- **WHEN** an add-in registers `HexIDE.private.` as its command prefix
- **THEN** registration is refused before the server is added

#### Scenario: The add-in changes its dictionary after registration
- **WHEN** an add-in removes a checked command and adds an unchecked one after registering
- **THEN** clients created for the registration retain the original claim and do not acquire the unchecked one


#### Scenario: Two servers offer the same client command
- **WHEN** only one server's add-in claims the command and the other server offers it in a lens or action
- **THEN** that other server's command does not invoke the first add-in's handler

#### Scenario: A claimed command applies an edit after typing
- **WHEN** the user types after the handler started and it submits an unversioned edit
- **THEN** the edit is refused without partial writes

#### Scenario: An add-in applies an edit after its handler completes
- **WHEN** the connection submits an edit with no claimed handler running
- **THEN** it receives the command-required refusal

### Requirement: A document SHALL be routed by extension, and each server told the identifier it declared
Routing SHALL key on the document's extension. Where a document is offered to more than one server, each
server SHALL be told the language identifier **that server declared**, rather than a single identifier
shared between them.

Two servers may legitimately disagree about what an extension means. A document carries exactly one language
identifier when it is opened, so a single shared table forces a winner and makes the loser wrong about every
file it sees. Each server has its own connection, and the protocol does not require two connections be told
the same thing — so telling each what it asked for dissolves the disagreement instead of adjudicating it.

An extension no entry claims SHALL route nowhere, and the document SHALL open with language features absent.
That is a normal outcome and SHALL NOT be reported as an error.

Every form, module and class the IDE offers SHALL carry an extension, including one that has no file yet, so
no URI scheme SHALL take precedence over the extension. A language identifier SHALL NOT act as a claim on its
own: the identifier a server declares names what it is told a document is, and which documents can reach it
is decided by the extensions it claims. Declaring `vb6` narrows an existing claim rather than creating one,
in the way the next requirement describes.

#### Scenario: Two servers claim one extension under different identifiers
- **WHEN** a document of that extension is opened
- **THEN** both servers receive it, each told the identifier it declared

#### Scenario: An extension nothing claims
- **WHEN** a document is opened whose extension no entry claims
- **THEN** it opens with language features absent and no error is reported

#### Scenario: A module with no file yet
- **WHEN** a module that has no file behind it is opened
- **THEN** it is routed by the extension its kind will be saved with, exactly as one with a file is

#### Scenario: An entry that names the language but claims none of its extensions
- **WHEN** an entry declares the identifier `vb6` and claims no VB6 extension
- **THEN** it is not offered the IDE's forms and modules

### Requirement: An add-in's servers SHALL exclusively claim its project type's documents
For a member opened by an add-in's project type, when that add-in has servers claiming its extension,
those servers alone SHALL claim it. Other servers SHALL neither start for nor receive it. Requests,
changes, saves and closes SHALL use the same claim. With no owner or no matching owner server, ordinary
routing SHALL apply; carried files SHALL retain ordinary routing. Registrations SHALL retain the
manifest id separately from the display origin.

#### Scenario: A contributed project member
- **WHEN** add-in X owns the project and its server claims `.bas`, also claimed by bundled and configured servers
- **THEN** only X's server starts and receives the open, hover, changes, save and close

#### Scenario: A HexIDE project
- **WHEN** the project has no contributing add-in, including a `.vbp` in a project group
- **THEN** ordinary extension and membership routing applies to all claimants

#### Scenario: A gap in the owner's claims
- **WHEN** X's server claims `.bas` but its project's document is `.frm`
- **THEN** ordinary routing applies to that document

#### Scenario: Another add-in's server
- **WHEN** Y owns the project and only X has registered a server for its extension
- **THEN** ordinary routing applies to that document

#### Scenario: A carried file
- **WHEN** a document is opened as a carried file
- **THEN** ordinary routing applies regardless of an owner id

#### Scenario: Registration origins
- **WHEN** a server is registered by an add-in
- **THEN** its registration retains that add-in's manifest id
- **AND** configuration entries and the bundled server have no add-in id

### Requirement: Windows path escapes SHALL be diagnosed without lenient parsing
The configuration loader SHALL reject invalid JSON string escapes and retain the parse error's field and
position while recommending forward slashes or doubled backslashes. It SHALL warn about escaped control
characters in path-bearing fields, naming the field and likely intended backslash path without changing
the value or rejecting the entry.

#### Scenario: An invalid escape in a Windows command path
- **WHEN** a command contains a single backslash followed by `U` in the JSON text
- **THEN** the file is rejected, the defaults remain, and the error includes repair guidance and its location

#### Scenario: A legal escape produces a control character in a path field
- **WHEN** `command`, `arguments` (the string or each array element), any `environment` value,
  `workingDirectory`, or `workspaceArtifact.path` contains a JSON escape that decodes to a tab, newline,
  carriage return, backspace, or form feed
- **THEN** the loader warns with the field (including its array index or environment variable name)
  and likely intended path, without rewriting the value
- **AND** ordinary entry validation still applies

### Requirement: Where one server must be chosen, a user's entry SHALL outrank a default
For the features that cannot combine two answers, entries SHALL be ordered by an explicit priority, and the
entries contributed as defaults SHALL rank below the value an entry takes when it does not state one.

Ordering must not fall to registration order, which is deterministic but accidental — it varies with
discovery, and discovery changes whenever a server is added or removed. A user who attaches a server for a
language the IDE already serves is expressing a preference, and should not have to discover a priority field
to have it honoured.

#### Scenario: A user attaches a second server for a language the IDE already serves
- **WHEN** a feature requires exactly one server
- **THEN** the user's entry is chosen over the default

#### Scenario: Another advertiser loses a one-answer feature
- **WHEN** folding ranges, document symbols, formatting or rename selects the highest-priority advertising claimant
- **THEN** each other advertising claimant SHALL record a never-sent explanation naming the winner's registration id and capability, once per capability per connection

### Requirement: Signature help SHALL select a non-empty answer within a shared budget
The registry SHALL ask eligible document claimants concurrently within a shared one-second budget.
Typed trigger characters SHALL select only claimants advertising that character in
`signatureHelpProvider.triggerCharacters`; explicit invocation SHALL ask all document claimants.
The highest-priority answer with at least one signature SHALL win, with registration order breaking ties.
Empty answers and answers exceeding the budget SHALL be ignored, and different servers' signatures SHALL
NOT be merged.

#### Scenario: The preferred server has no signatures
- **WHEN** the highest-priority server returns an empty signatures array and another returns signatures
- **THEN** the other server's answer is shown

#### Scenario: A typed trigger belongs to one server
- **WHEN** a character triggers signature help
- **THEN** only claimants advertising that character are asked

#### Scenario: A preferred server exceeds the budget
- **WHEN** one server has not answered after one second and another has returned signatures
- **THEN** the available answer is used without waiting for the slow server

### Requirement: A server SHALL be given the project's working directory
Each server SHALL be started with the current project's working directory as its working directory, and told
that directory as its workspace root, unless its entry states otherwise.

Servers routinely resolve their own configuration relative to where they are run. A server started somewhere
arbitrary reads none of the user's settings for it and reports subtly different results with no indication
why — a wrong answer rather than a missing one.

Where a project's working directory changes during a session, running servers SHALL be restarted so that
none continues against a root that no longer describes the project. **Every document open in an editor at
that moment SHALL be offered again to each restarted server that claims it**, before any change to it is
sent. A restarted connection starts with nothing open; without that, the next change to a document the
developer already had open reaches a server that was never told it exists, and every document except the
one whose opening happened to trigger the restart goes silently dark. A project's first save moves its
directory, so this is the ordinary path rather than a corner.

**Where that directory does not exist, the server SHALL still be started**, inheriting the IDE's own working
directory, and SHALL still be told the project's directory as its workspace root. The two are separate
questions — *where the process runs* and *which tree it analyses* — and they only coincide by accident. A
chosen directory may name a folder that does not exist yet.
Starting a process there instead fails outright, which costs the whole connection and every language feature with it.

The IDE SHALL NOT create the directory in order to launch there. Nothing reaps these directories, so one
created per server start would accumulate with no owner, and a directory that exists would then no longer
mean the project has content in it.

A working directory named by the server's **own entry** SHALL NOT be checked for existence and SHALL be used
as given. Somebody who named one meant it, and a name that does not resolve is a configuration error they
can correct and must be told about; inheriting silently there would start the server against the wrong tree,
which is a wrong answer rather than a failure.

Where a server cannot be started, the reported reason SHALL name the working directory it was to be started
in. The operating system's own message for an unusable working directory does not name it, so a report
without it points at the executable for a fault that has nothing to do with it.

Where a project has neither a project file nor a chosen folder, the workspace query SHALL return no root
and SHALL NOT allocate a scratch folder. That project SHALL contribute no workspace folder. A launch
refused solely because a workspace placeholder cannot be filled SHALL leave the registry entry
`NotStarted`, retain its last failure, and log the warning only once per entry. A later document open
SHALL retry it. The first project save SHALL start a waiting entry for known open documents without
requiring another document open. Scratch file storage SHALL NOT supply a workspace or artifact root. The reason SHALL explain that no project
is open or the project has not been saved yet. Other startup failures SHALL remain terminal.

#### Scenario: A server that reads its own configuration from the workspace
- **WHEN** a server is started for a project
- **THEN** its working directory and workspace root are the project's working directory

#### Scenario: A project that has not been saved yet
- **WHEN** the workspace is queried for a project with neither a project file nor a chosen folder
- **THEN** no root or workspace folder is returned and no folder is chosen

#### Scenario: A placeholder server waits for the first save
- **WHEN** a launch requires a workspace and the project has no chosen folder
- **THEN** the connection remains NotStarted with the refusal reason retained
- **AND** writing the first project file starts the server in its saved folder and reopens known documents

#### Scenario: An entry naming a working directory that is not there
- **WHEN** a server's own entry names a working directory that does not exist
- **THEN** the server does not start, and the reported reason names that directory

#### Scenario: The root moves while documents are open
- **GIVEN** two documents open in editors
- **WHEN** a project save or startup-project change moves the workspace root
- **THEN** the running servers SHALL restart at the new root without waiting for another document to open
- **AND** each restarted server is told both documents are open with their latest text before it is sent a change to either

### Requirement: Connection cards SHALL refresh their open-document counts
The registry SHALL notify connection views after opening or closing a document, including closing for
rename, so each server's card reflects its current tracked document count. This SHALL apply to both
Full and Incremental sync, including the first document that starts a server (#2485).

#### Scenario: A document starts its server
- **WHEN** a document is opened and its server starts lazily
- **THEN** the connection card refreshes after the document is tracked and shows one open document

#### Scenario: An already running server gains or loses a document
- **WHEN** another document opens, a document closes, or a document closes for rename
- **THEN** the card refreshes to reflect the server's updated tracked document count

### Requirement: A malformed entry SHALL fail alone, and visibly
An entry that cannot be used SHALL NOT prevent other entries from being used, and SHALL NOT prevent the IDE
from starting. An entry missing information required to reach a server SHALL be rejected. An entry carrying
information the IDE does not recognise SHALL be kept and reported, not silently ignored.

The distinction is between *"you left out something I need"* and *"you wrote something I do not understand"*,
and it matters because the common failure is a misspelled field name. Silently ignoring it produces an entry
that fails for no visible reason.

Failures SHALL be reported somewhere a user can see, not only to a log. This is the case where the usual
log-and-continue is insufficient: a language server that is absent, and one that is attached with nothing to
say, present identically to the user, and there is already a defect of exactly that shape on record.

Changes to the configuration SHALL take effect when the IDE next starts. A language server is a process
rather than data, and partial live application — new entries taking effect while changed ones do not — would
be indistinguishable from a defect.

JSON syntax errors SHALL report the file, 1-based line and character column, and the JSON path
verbatim through localized prose. UTF-8 byte offsets SHALL be converted to editor character columns.
The log SHALL retain an English report.

#### Scenario: A missing comma follows non-ASCII text
- **WHEN** a JSON syntax error follows non-ASCII text on a line of the configuration
- **THEN** the report names the 1-based character column rather than the UTF-8 byte offset

#### Scenario: One entry is malformed
- **WHEN** the configuration contains an entry that cannot be used
- **THEN** every other entry still applies, and the failure is reported rather than only logged

#### Scenario: A field name is misspelled
- **WHEN** an entry carries a field the IDE does not recognise
- **THEN** the entry is kept and the unrecognised field is reported

#### Scenario: A pipe role is misspelled
- **WHEN** a pipe entry carries an unrecognised nonblank `pipeRole`
- **THEN** the entry is kept, the value is reported, and the role falls back to `connect`

### Requirement: A newly named command SHALL be shown before it is run
Where configuration names an executable to launch, and that command has not previously been seen for that
entry, the IDE SHALL make the command visible to the user before acting on it.

Typing a path into one's own configuration is consent; a file appearing with a path in it is not. The
configuration is an ordinary file that any process running as the user may write, and an entry naming an
executable is launched on every start thereafter — so without this, writing that file is a durable way to
have the IDE run something on a user's behalf indefinitely and silently.

This SHALL NOT require signing, a consent store, or revocation. Those are proportionate to loading code into
the IDE's own process; a language server is a separate process the user already installed. What is required
is only that the launch is not silent the first time.

#### Scenario: An entry's command changes
- **WHEN** an entry names a command not previously seen for that entry
- **THEN** the command is surfaced to the user before the server is started

### Requirement: Every document the editor opens SHALL be offered to the language layer
Every text document the IDE opens in an editor SHALL be opened to the language client, kept synchronized
while it is edited, and closed when its editor closes — including documents the IDE does not itself compile
or understand.

Routing already decides correctly which servers, if any, claim a document. That decision is only ever
reached for documents an editor hands over, so an editor that does not hand its documents over makes the
whole configuration inert for exactly the file types it exists to serve. This requirement is upstream of
routing: it says every editor participates, not which server wins.

A document no server claims SHALL still be offered. Whether anything claims it is the language layer's
answer to give, and an editor that decides in advance not to ask would have to hold an opinion about file
types — which is the coupling the configurable server list removed.

#### Scenario: A file the project carries but does not compile
- **WHEN** the developer opens a carried file whose extension a configured server claims
- **THEN** that server receives the document, and its diagnostics are rendered in that editor

#### Scenario: A carried file nothing claims
- **WHEN** the developer opens a carried file whose extension no server claims
- **THEN** it opens normally with language features absent, no server is started, and no error is reported

#### Scenario: A carried file is edited and closed
- **WHEN** the developer edits a carried file and later closes it
- **THEN** the changes are synchronized as for any other document, and the servers are told it closed

### Requirement: A document on disk SHALL be identified by a URI carrying its extension
A document that has a file SHALL be identified to servers by that file's `file:` URI — a form, module or
class of the project exactly as much as a file the project carries. A form, module or class that has no file
yet SHALL be identified as `untitled:<project>/<name>.<ext>`: the project's name, the document's own name,
and the extension its kind will be saved with.

Routing keys on the extension, so an identifier that discards it cannot be routed. The two schemes are not
a preference: a document with no file cannot have a `file:` URI, and a document with a file must not be
given an opaque one, or it becomes unroutable and unopenable by any server that wants to read it from disk.

A file in a folder the IDE chose, such as the temporary folder the `--newproject` option saves a project into,
SHALL be named by its `file:` URI like any other: it is where the bytes are, and it is inside the root servers are told about.
Naming it `untitled:` would show a server that indexes that root the same module twice, once from disk and
once from the editor. A saved document whose file has since disappeared SHALL keep its `file:` URI:
`untitled:` means a document that has no file yet, not one whose file is missing.

The `untitled:` name SHALL use the document's name, never a file name — there is no file — and SHALL be
written without a leading slash and percent-encoded, one spelling only. Two spellings of one name are two
documents to a server, and a server may reject a name that is not strictly valid without replying at all.
Two `untitled:` names SHALL be compared without regard to case, as VB6 compares the names they are made of.

A document's wire name is not its identity inside the IDE. It SHALL be fixed when the document is opened to
the language layer and SHALL change only as the next requirement describes, never by reading the document's
current path: a build repoints every path into a temporary folder and back, and that is not a move.

#### Scenario: A carried file is opened
- **WHEN** a carried file is offered to the language layer
- **THEN** it is identified by a `file:` URI whose extension is the one servers match against

#### Scenario: A document with no file behind it
- **WHEN** a form or module the IDE holds only in memory is offered to the language layer
- **THEN** it is identified as `untitled:` followed by its project's name, its own name and the extension of
  its kind
- **AND** it is routed by that extension

#### Scenario: A saved module is opened
- **WHEN** a module of a saved project is offered to the language layer
- **THEN** it is identified by the `file:` URI of its file, and a server may read that file

#### Scenario: A module in a project not yet saved
- **WHEN** a module has been added to a project that has never been saved, which writes no file for it (#500)
- **THEN** it is identified as `untitled:` followed by its project's name, its own name and `.bas`

#### Scenario: Building the project
- **WHEN** the project is built and every path is temporarily pointed elsewhere
- **THEN** no server is told any document closed, opened or moved

### Requirement: A server that asked to hear about saves SHALL be told about them
The client SHALL declare that it can send save notifications, and SHALL send one when a document it has
opened is written to disk — to each server claiming that document that asked for them, and to no other.
Whether a server asked SHALL be read from what it declared at initialization.

A server that defers its analysis to save is otherwise indistinguishable, from inside the IDE, from one
that is broken: it connects, it initializes, and it answers nothing. Deferring is the ordinary choice for
anything expensive, so the servers most worth attaching are the ones most likely to be silenced by this.

Declaring and gating SHALL land together. A client that gates on what the server declared without first
declaring its own half creates a deadlock in which both parties are correct and nothing happens: the
server withholds the capability because the client never claimed it, and the client declines to send
because the server did not ask.

#### Scenario: A server that asked for save notifications
- **WHEN** a document it has open is saved
- **THEN** it is told, after the current text has been sent

#### Scenario: A server that did not ask
- **WHEN** a document it has open is saved
- **THEN** it is not told, and nothing is reported as an error

#### Scenario: Two servers claiming one document, only one of which asked
- **WHEN** the document is saved
- **THEN** only the server that asked is told

### Requirement: A save notification SHALL carry the text only when the server asked for it
Where a server declared that save notifications should include the document's text, the client SHALL send
the text it last gave that server. Where it did not, the client SHALL omit the text entirely rather than
sending an empty or null value.

The distinction is not cosmetic. A server tests whether the field is present to decide between reading
the document from disk and using what it was handed, so a null sent in place of an absent field selects
the wrong branch — and it does so silently, which is the failure mode this capability's whole area keeps
producing.

The client SHALL send the document's current text, not a version the server has yet to receive. A save
announced against text the server was never given describes a file it cannot see, which is worse than not
announcing it at all.

#### Scenario: The server asked for text
- **WHEN** a saved document is announced to it
- **THEN** the text accompanies the notification, and matches what the editor wrote

#### Scenario: The server did not ask for text
- **WHEN** a saved document is announced to it
- **THEN** the notification carries no text field at all

#### Scenario: A document saved while an edit is still settling
- **WHEN** the document is saved before pending changes have been sent
- **THEN** those changes are sent first, so the save describes what the server holds

### Requirement: Every write of a document to disk SHALL count as a save
A save notification SHALL follow any path that writes an open document to its own file, including paths
that involve no editor — saving a project, saving every project, and saving from the prompt shown when
something closes with unsaved work.

Raising this in an editor would miss the IDE's primary save gesture, which writes every form and module
without an editor being involved at all. Writing a copy elsewhere is not a save of the document and SHALL
NOT be announced: building an executable writes every document to a temporary location and then restores
the model, and announcing those would report saves the developer never made.

#### Scenario: Saving the project from the File menu
- **WHEN** the developer saves a project whose documents are open
- **THEN** each open document's servers are told it was saved

#### Scenario: Building an executable
- **WHEN** the documents are written to a temporary location as part of producing a binary
- **THEN** no save is announced, because the developer's files were not written

### Requirement: A document SHALL be offered to every server that claims its language
The IDE SHALL route a document by its language identity, derived from the document's extension, and SHALL
offer it to **every** registered server claiming that language, subject to the ambiguity rule below, rather
than selecting one. Where more than one
server answers, the IDE SHALL combine their results: diagnostics from all sources SHALL be shown together,
and list-shaped results SHALL be concatenated except where a feature defines its own selection or merge
rule. Completion SHALL follow the bounded, deduplicated merge below.

Routing to a single server is the simpler design and the wrong one. The arrangement it forecloses — a
language server and a separate linter or checker on the same file — is ordinary rather than exotic, and it is
the arrangement the wider ecosystem is built around. The asymmetry decides it: a combining router can be
configured down to one server, while a router that picks one cannot be widened without changing every caller.

Language identity SHALL come from the document's extension rather than from its role in the project, with
one exception, below, that only ever narrows the set of servers a document reaches. A project member's kind
is a project-file concept, and the documents most likely to need a second server — files carried alongside
the project rather than compiled by it — have no such kind.

**An extension another language also uses SHALL NOT be enough, on its own, to receive a project's forms,
modules and classes.** A project member is VB6 whatever its extension shares, so where its extension is
ambiguous it SHALL be offered only to servers whose claim establishes VB6: one that claims a **VB6** extension
no other language uses — every VB6 source extension but `.cls` — or that declares the identifier `vb6`.
Stated as "an extension no other language uses", the rule would be met by any server claiming any extension
of its own, which is the opposite of its purpose. A file the project carries is not
known to be VB6, and SHALL be routed by its extension, except that a VB6 entry SHALL receive a carried
`.cls` only when its first non-blank line equals `VERSION 1.0 CLASS` case-insensitively. This content
claim SHALL be recorded on open or reload and retained through edits until the next open. The alternative costs a started process and the
developer's source sent to a server with nothing to say about it, for every class module in the project.

#### Scenario: Two servers claim the same language
- **WHEN** a document is opened whose language is claimed by more than one registered server
- **THEN** every claiming server receives the document, and their diagnostics are shown together

#### Scenario: No server claims the language
- **WHEN** a document is opened whose language no registered server claims
- **THEN** the document opens normally with language features absent, and nothing is reported as an error

#### Scenario: A class module and a server claiming only the shared extension
- **GIVEN** a server entry whose only VB6-looking claim is `.cls`, and which does not declare `vb6`
- **WHEN** a class module of the project is opened
- **THEN** that server does not receive it, and the VB6 server does

#### Scenario: A carried file with the shared extension
- **GIVEN** the same server entry
- **WHEN** a `.cls` file the project carries is opened
- **THEN** that server receives it

#### Scenario: A carried LaTeX class does not reach VB6
- **WHEN** a carried `.cls` opens without `VERSION 1.0 CLASS` as its first non-blank line
- **THEN** VB6 entries do not receive it, while other extension claimants still do
- **AND** editing the signature does not change routing until it is reopened

### Requirement: Features that cannot combine SHALL select one server by stable identity
Where combining answers is meaningless — formatting a document, or renaming a symbol — the IDE SHALL select
exactly one server. Every registered server SHALL carry an identity that is stable across restarts, and
selection SHALL be expressed in terms of that identity.

Two edits to the same document cannot both be applied, so these features need a winner rather than a merge.
The identity requirement is what makes choosing one *expressible*: a server known only by its position in a
list cannot be named in a setting, referred to in a message, or remembered between sessions.

Where several servers remain eligible, selection SHALL be deterministic: an explicit priority where one is
declared, and registration order otherwise. Registration order alone is deterministic but accidental, because
it varies with discovery — which changes when a server is installed or removed.

#### Scenario: Two servers offer to format the same document
- **WHEN** a format is requested and more than one registered server offers formatting
- **THEN** exactly one server's edits are applied, chosen by declared priority and then registration order

### Requirement: Requests SHALL be gated on the capabilities the server advertised
For each request, the IDE SHALL send it only to servers that advertised support for it during
initialization, and SHALL treat an unadvertised feature exactly as it treats an absent server — returning
the same empty or absent result rather than raising an error.

A server states what it implements; calling it for anything else produces routine failures indistinguishable
from a broken server, and gives a reader no way to tell "not supported here" from "not working". Reusing the
existing degradation path means gating changes nothing for any caller.

The IDE SHALL NOT interpret an empty capability set as support for everything. A server that advertises
nothing is stating that it serves nothing, and a client that overrides that statement cannot detect the same
omission in any other server.

A capability SHALL be recognised in each of the forms the protocol permits it to take, including both a plain
flag and an options object. A capability arriving in a legal form the IDE fails to parse SHALL NOT prevent
initialization from completing.

The last paragraph is not defensive coding. A parse failure during initialization leaves the connection
uninitialized, which disables **every** language feature including diagnostics — so a single capability
arriving in its other legal shape silently costs the whole backend.

#### Scenario: A feature the server did not advertise
- **WHEN** a language feature is requested that the answering server did not advertise
- **THEN** the request is not sent, and the caller receives the same result it receives when no server is running

#### Scenario: A capability advertised as an options object
- **WHEN** a server advertises a capability as an options object rather than a plain flag
- **THEN** the capability is recognised as supported and initialization completes normally

### Requirement: Connections SHALL be observable
The IDE SHALL expose its language-service connections as inspectable state: for each, a stable identity, what
kind of connection it is, its current state, the languages it serves, and the capabilities it advertised as
received. A server that is configured but not yet started SHALL be observable as such, rather than absent.

This exists so the question people actually bring to a language service — *why is this file getting no help?*
— has an answer. Without it, a server that is quiet because nothing triggered it is indistinguishable from
one that is missing, misconfigured, or crashed, and those need different responses.

Advertised capabilities SHALL be retained as received rather than reduced to a summary. A summary invented
now will be wrong for a server not yet met, and the raw answer is the only honest response to "why is this
feature unavailable here".

The connection description SHALL NOT be specific to one protocol. A debug connection has the same properties
worth showing, and the shape a user interface consumes should not need rebuilding to gain a second kind.

#### Scenario: A configured server that has not started
- **WHEN** a server is configured for a language and no document of that language has been opened
- **THEN** the connection is observable, and is distinguishable from a server that failed to start

### Requirement: Absolute pipe names SHALL reach Unix domain sockets on Unix hosts
On Linux and macOS, the pipe transport SHALL use an absolute `pipeName` verbatim as a Unix domain socket
path. A bare name SHALL use .NET's `/tmp/CoreFxPipe_<name>` endpoint instead. On Windows the transport
SHALL continue to use Windows named pipes.

#### Scenario: Connecting to a raw Unix domain socket peer
- **GIVEN** a server listening on a raw Unix domain socket at an absolute path on Linux or macOS
- **WHEN** the pipe transport connects with that path as `pipeName`
- **THEN** JSON-RPC messages round trip over that socket with Content-Length framing

### Requirement: Servers SHALL start on first use and own their transport
A server SHALL be started when a document of a language it claims is first opened, and not before. Each
registered server SHALL carry its own transport configuration.

Starting every configured server on project open spends time and memory on languages a project does not
contain, and lets an absent or broken server for an unused language degrade startup for everyone. Transport
is per-server because servers do not agree on one: a single global choice cannot describe two servers that
communicate differently, and the transport a server needs is a property of that server.

#### Scenario: A project containing no documents of a configured language
- **WHEN** a project is opened that contains no document of some configured language
- **THEN** that language's server is not started

### Requirement: The client SHALL ask a server to describe its own work, and SHALL be able to change its mind
The client SHALL declare a trace level when it initializes a connection, SHALL take that level from
per-server configuration, and SHALL be able to change it on a running connection. It SHALL NOT report a
level as having been refused, because no such signal exists.

A wire trace shows what was said. A server's own trace shows why it said it, which is the half a server
author cannot reconstruct from the outside. The two answer different questions and an author chasing a
failure wants both interleaved.

The initial level travels in the initialization request and so must be known before the process exists,
which is why it belongs in configuration; changing it afterwards is what the protocol's own notification is
for. Reporting a refusal is impossible rather than merely unimplemented: that notification carries no reply,
and the protocol defines no capability by which a client can discover whether a server honours tracing at
all. Measured against five servers, every one accepted the request and four then said nothing. The only
honest report is that the server was asked and has not answered.

#### Scenario: Starting a server with tracing on
- **WHEN** a server is configured to start with tracing enabled
- **THEN** the level is declared in its initialization request

#### Scenario: Turning tracing up on a running server
- **WHEN** the developer raises the level on a connection that is already up
- **THEN** the server is told, without being restarted

#### Scenario: A server that ignores it
- **WHEN** a server accepts the request and emits nothing
- **THEN** the IDE reports that it was asked and nothing has arrived, rather than reporting a refusal

### Requirement: What a server says about itself SHALL reach somewhere a person can see
The client SHALL surface a server's own trace output and its log messages rather than discarding them, and
SHALL rank their severities as the protocol defines them, including severity values introduced after the
version this client targets. `window/showMessage` SHALL use a localized status-bar format, with
a distinct error form, while preserving the server’s message text.

A server that starts, connects and then serves nothing explains itself over exactly these channels, and they
are the only account it can give. Discarding them leaves a misconfigured server indistinguishable from a
broken IDE, which is the failure this client's connection diagnosability was built to end and did not
finish.

Severity has to be right for a reason beyond tidiness. An unknown value mapped to a middle rank makes a
newer protocol version's *noisiest* channel the loudest thing in the record, so a client that guesses
upward is worse than one that does not recognise the value at all.

#### Scenario: A server explaining a misconfiguration
- **WHEN** a server reports a problem with its own setup
- **THEN** that report reaches a surface the developer can read, rather than only a discarded log level

#### Scenario: Per-server output remains readable without capture
- **WHEN** a server sends `window/logMessage` or stderr, or HexIDE records a workspace-generation note
- **THEN** the Language & Debug Servers view SHALL show that output on the corresponding server's card as it arrives
- **AND** log messages SHALL retain their numeric protocol type, including unknown types
- **AND** output received before opening the view SHALL remain available without arming protocol capture
- **AND** each server SHALL retain at most its latest 65,536 characters, indicating discarded text with an ellipsis
- **AND** the server's protocol inspector SHALL remain one action away

#### Scenario: Running commentary reaches the default log
- **WHEN** a server sends `window/logMessage` with type 4 (Log)
- **THEN** the client SHALL write it at Information so the default log retains it
- **AND** type 5 (Debug) SHALL remain at Trace

#### Scenario: A severity this client does not know
- **WHEN** a server sends a severity introduced after the version this client targets
- **THEN** it is not ranked above severities the client does know

### Requirement: The client SHALL ask servers that answer only when asked
A server MAY deliver diagnostics by answering `textDocument/diagnostic` requests instead of publishing
them. The client SHALL support that model as well as the published one, because a server that only answers
when asked is otherwise indistinguishable from a broken one: it starts, completes the handshake, advertises
honestly, and then says nothing about the developer's code for as long as it runs.

The client SHALL declare its ability to ask, and SHALL ask only of a server that advertised the capability.
Both halves are required and neither alone is sufficient: gating on an advertisement the client never
invited produces a state in which both parties are correct and nothing happens, which is the deadlock
already recorded for save negotiation.

A server that does not advertise the capability SHALL NOT be reported as deficient. Its silence is a
complete and correct answer — it publishes instead — and treating the absence as a missing feature would
blame every conformant publishing server for the way it conforms.

The client SHALL ask when a document is opened, after it changes, and when it is saved. For these triggers
it SHALL NOT introduce pacing of its own: the edit stream is already coalesced before it reaches the client, and
a second authority over the same question would answer it differently.

A document pull answered ContentModified (`-32801`) or ServerCancelled (`-32802`) SHALL be retried,
unless ServerCancelled carries `data.retriggerRequest: false`. Retries SHALL wait 250 ms initially,
doubling to a 4-second cap, and SHALL stop when the document closes, changes, a newer pull supersedes them,
or the connection is replaced. Each retry SHALL be recorded as its own protocol request.

A server MAY additionally ask to be asked again, and the client SHALL honour that by re-requesting every
open document. It is the only means such a server has of reporting a change that is not a document — its
own configuration, a rule set, something it watches — and without it the editor would keep showing answers
derived from a configuration that no longer exists, with no event that would ever correct them.

#### Scenario: A server that only answers when asked
- **WHEN** such a server claims a document and that document is opened
- **THEN** the client asks it for that document's diagnostics
- **AND** what comes back reaches the editor as markers

#### Scenario: A server that publishes
- **WHEN** a server did not advertise that it answers when asked
- **THEN** the client does not ask it
- **AND** nothing reports that server as missing a capability

#### Scenario: The document changes
- **WHEN** an open document is edited
- **THEN** the client asks again, and the answer replaces what that server last said about the document

#### Scenario: A diagnostic pull is temporarily unavailable
- **WHEN** a document pull is answered ContentModified and the document remains open and unchanged
- **THEN** the client asks again after back-off and publishes the successful report

#### Scenario: The server refuses a diagnostic retry
- **WHEN** a document pull is answered ServerCancelled with `data.retriggerRequest: false`
- **THEN** the client does not retry that request

#### Scenario: The document closes during diagnostic back-off
- **WHEN** the document closes before a retry is sent
- **THEN** that retry is not sent

#### Scenario: The server says its answers are stale
- **WHEN** such a server asks for diagnostics to be refreshed
- **THEN** the client asks again about every open document, rather than refusing

#### Scenario: A server that both publishes and offers to answer
- **WHEN** a server advertises that it answers when asked and also publishes unbidden
- **THEN** the client takes only what it answers, so that one source of truth decides the document's marks

### Requirement: An answer that says "nothing has changed" SHALL preserve what it refers to
A server answering a diagnostics request MAY say that its previous answer still stands rather than
repeating it. Such an answer carries no diagnostics, and the client SHALL treat it as leaving that server's
diagnostics for the document exactly as they were — never as an empty set.

The distinction is the whole purpose of the model's result identifiers and it fails destructively if
missed: an answer meaning "what I told you before is still true" would erase precisely the diagnostics it
was sent to preserve, and it would do so only on the second request, so the markers would appear correctly
and then vanish.

To make such an answer possible the client SHALL retain the identifier the server gave with its last answer
for a document and send it back with the next request for that document. It SHALL send the identifier the
server named for itself where the server named one, so a server distinguishing its own answers from another
party's can do so.

Where a request has been overtaken — the document changed again before the answer arrived — the client
SHALL discard the answer rather than publish it, because it describes text that is no longer open.

#### Scenario: The server says its previous answer still stands
- **WHEN** the client asks again and the server answers that nothing has changed
- **THEN** the diagnostics already shown for that document remain shown

#### Scenario: An answer arrives after the document moved on
- **WHEN** a further change is made before an answer to an earlier request arrives
- **THEN** that answer is discarded rather than rendered

#### Scenario: The document is closed
- **WHEN** a document served this way is closed
- **THEN** that server's diagnostics for it are cleared, since it has no way to withdraw them itself

### Requirement: A document whose wire name changes SHALL be closed and reopened
Where a document's wire name changes while it is open, each server that has it open SHALL be told it closed
under the old name and then that it opened under the new one, with its current text, in that order on each
connection. The name changes when a document is written to a file for the first time, when it is saved to a
different file, and — for a document with no file — when its name or its project's name changes. Where the
change was caused by a save, a server that asked to hear about saves SHALL be told under the new name.

This is the shape the protocol itself prescribes for a rename, and for the reason it gives: more than the
name can change, including which servers claim the document. Sending both without ordering them lets a
server see two open documents for one file, or close the one it has just been given.

Nothing a developer set on the document SHALL move: its breakpoints and bookmarks belong to the document,
not to the name it is known by on the wire.

Diagnostics SHALL follow the name. Those published or injected under the old name SHALL be withdrawn as the
document is closed under it, whether or not the server that published them withdraws them itself, and the
document SHALL show those that arrive under the new one. A server is entitled to say nothing on close, and a
marker left under a name nothing answers to any more cannot be cleared by anything afterwards.

#### Scenario: Saving a form for the first time
- **GIVEN** a form with no file, open in the editor as `untitled:Project1/Form1.frm`
- **WHEN** the developer saves it to `Form1.frm`
- **THEN** each server that had it open is told it closed as `untitled:Project1/Form1.frm`
- **AND** only then that it opened under the `file:` URI of `Form1.frm`
- **AND** its breakpoints and bookmarks are unchanged

#### Scenario: Renaming a form that has a file
- **WHEN** a saved form is renamed
- **THEN** its wire name does not change, because its file has not

#### Scenario: Renaming a module that has no file
- **WHEN** a module with no file is renamed
- **THEN** each server that had it open is told it closed under the old name and opened under the new one

#### Scenario: Diagnostics on a document that gains a file
- **GIVEN** a document showing diagnostics from a server and from a build
- **WHEN** it is saved for the first time
- **THEN** no diagnostic remains recorded under the name it had before

### Requirement: The client SHALL declare the reply shapes it reads
Where the protocol lets a client's declaration decide the shape of a reply, the client SHALL declare a shape it
reads whenever the shape sent without the declaration carries less of what the client keeps. It SHALL NOT
declare a shape it cannot read.

A server that honours the declaration sends the most basic shape to a client that did not make it, and no error
says so. Servers that send the richer shape regardless hide the omission (hexide-io/HexIDE#463).

#### Scenario: Symbols from a server that sends the tree only when told
- **WHEN** a server that honours the declaration is asked for the symbols of a document that nests them
- **THEN** it answers with the tree, and the symbols arrive nested as the document declares them

### Requirement: The client SHALL declare whole-line folding while it reads folds by line
The client SHALL read a server fold's start and end characters, defaulting each absent character to the
length of its line, and SHALL NOT declare `lineFoldingOnly`. A collapsed server fold SHALL leave the text
before its start visible, without repeating that text as a title.

Nested folds sharing a start SHALL both survive updates. Each surviving range SHALL retain its folded state
after edits and server answers, independently of list order or another range disappearing. A returning server range
absent from the preceding update SHALL take its default folded state.

#### Scenario: A fold ends before an indented closing delimiter
- **WHEN** an external backend sends a fold ending at the character before a closing delimiter
- **THEN** the delimiter stays visible when the fold is collapsed

#### Scenario: A procedure fold disappears while its attribute run remains
- **WHEN** a procedure and its attribute run share a fold start and the next answer omits the procedure fold
- **THEN** the attribute run keeps its own folded state

### Requirement: Server work-done progress
The client SHALL advertise `window.workDoneProgress`, accept string and integer tokens through
`window/workDoneProgress/create` with a null result, and surface `$/progress` work-done begin/report/end
in the status bar. Progress SHALL name the originating registration’s display name and separate title
and message with a colon, omitting absent parts. Server titles and messages SHALL be flattened and capped at 200 characters together.
Tokens SHALL be scoped to their connection. End and disconnect SHALL finish progress immediately without
erasing a later status message from another operation. Temporary feedback SHALL retain the bar for its
duration, with the latest persistent text deferred underneath; an ended progress line SHALL NOT return
afterwards. Recording deferred text SHALL NOT advance `MessageVersion`; displaying it SHALL advance it.
Cancellation and partial-result progress are not supported.

#### Scenario: An attached server indexes a workspace
- **WHEN** a server creates a token and sends begin followed by report
- **THEN** the status bar shows its title, latest message and optional percentage with its registration’s display name in a localized format
- **AND** omitted report fields retain their prior values
- **WHEN** the server sends end or disconnects
- **THEN** its progress is removed immediately and any remaining task can be shown

#### Scenario: Progress arrives while temporary feedback is visible
- **WHEN** begin or report arrives during a temporary status message
- **THEN** the temporary message SHALL remain for its duration and the latest persistent text SHALL be remembered
- **AND** recording deferred text SHALL NOT advance the displayed message's `MessageVersion`
- **WHEN** the duration ends
- **THEN** the latest persistent text SHALL appear, or the previous persistent text if no update arrived
- **AND** progress that ended meanwhile SHALL NOT reappear
- **AND** a further temporary message SHALL replace the current one immediately and restart its duration

#### Scenario: A server begins without creating a token
- **WHEN** a server sends work-done begin without a prior create request
- **THEN** its progress is accepted and displayed

### Requirement: Subprocess launch SHALL accept argument lists and environment overrides
For stdio and launched pipe servers, the IDE SHALL accept nullable `arguments` as either a legacy
command-line string or an array of strings. Each element of an array SHALL reach the child as one argument, untrimmed.
Pipe placeholders SHALL expand within each element. A nullable
`environment` map SHALL override only the named inherited environment variables. Processes SHALL be launched
without a shell or tty.

#### Scenario: Arguments needing embedded quoting
- **WHEN** an entry supplies an argument array containing spaces, quotes or empty strings
- **THEN** the child receives each element as one argument with its contents preserved

#### Scenario: One environment override
- **WHEN** an entry supplies an environment variable value
- **THEN** the child receives that value and inherits variables not named in the map

### Requirement: A server's command SHALL NOT be looked for in a current folder
A `command` that is a name SHALL be looked for beside the IDE, on Windows in the system folders, and in the folders `PATH`
gives as full paths. A `command` that is a path but not a full one SHALL be taken from the IDE's own folder. On Windows a server SHALL be
started with `NoDefaultCurrentDirectoryInExePath` set, unless its entry's `environment` sets it, where an empty value SHALL
remove it.

#### Scenario: A bare name
- **WHEN** an entry's `command` is `clangd`, and the project's folder and a folder on `PATH` each hold one
- **THEN** the one on `PATH` is started

#### Scenario: A server installed as a .cmd
- **WHEN** a server's `.cmd` runs `node`, and the project's folder holds a program of that name
- **THEN** the one on `PATH` runs

#### Scenario: Part of a path
- **WHEN** an entry's `command` is `bin/server`, and the project's folder holds one
- **THEN** the project's isn't started

### Requirement: What the IDE fills in SHALL be one argument
`{workspaceDir}` and `{workspaceUri}` SHALL each reach the server whole, within the argument that holds them, however the entry
writes its arguments and whatever the folder is called, a server that is a `.cmd` or `.bat` included. Where that can't be done, or
a shell the entry names could read the value as commands, the server SHALL NOT be started, and the reason SHALL say what to change
without giving the arguments.

#### Scenario: A space in the folder's name
- **WHEN** `arguments` is `--root {workspaceDir}` and the project is in `My Project`
- **THEN** the server receives `--root` and the folder's path, as two arguments

#### Scenario: An ampersand in the folder's name
- **WHEN** a server's `.cmd` is given `{workspaceDir}` and the project is in `R&D`
- **THEN** it receives the folder's whole path

#### Scenario: A shell as the command
- **WHEN** an entry's command is `cmd /c` with `{workspaceDir}` in it, and the project is in `R&D`
- **THEN** the server isn't started, and the reason says to name the program as the command

### Requirement: A connection's credentials SHALL NOT reach the log or a failure
Wherever the client names a WebSocket endpoint, in its log, in the failure it reports and in the server's own row, it SHALL
mask the endpoint's user information and each query and fragment parameter's value. Where an endpoint can be read two ways,
it SHALL mask what either reading calls a credential. A launched server's arguments SHALL be logged at Debug only. This masks
HexIDE's own text naming a configured endpoint, not a message that crossed the wire.

#### Scenario: A token in a WebSocket endpoint
- **WHEN** a WebSocket entry's endpoint carries a password or a `token` query parameter and its connection fails
- **THEN** the log, the failure, the capture's lifecycle row and the window's step detail SHALL name the endpoint with `<redacted>` in place of each
- **AND** the host, port, path and parameter names SHALL be kept

#### Scenario: A password holding a character that ends a host
- **WHEN** an endpoint is `wss://me:abc/def@host/lsp`
- **THEN** it is named as `wss://<redacted>@host/lsp`
- **AND** one with a `?` or `#` before its last `@`, such as `wss://me:ab?cd@host/lsp`, is named as `wss://<redacted>`

#### Scenario: A server's row in the window
- **WHEN** the Language & Debug Servers window lists a server whose WebSocket endpoint carries a password
- **THEN** its row shows the endpoint with `<redacted>` in place of the password

#### Scenario: A key on a launched server's command line
- **WHEN** a stdio, TCP or named-pipe entry launches a command with a key among its arguments
- **THEN** the Information log SHALL give the executable and the number of arguments, and not the arguments
- **AND** the Debug log SHALL give the arguments

### Requirement: A launched pipe server can be told its owner's process ID
For a launched pipe server, the client SHALL replace every `{pid}` in the configured arguments with
HexIDE's process ID as invariant decimal digits. This substitution SHALL work without an open workspace.
The server is responsible for watching that process; the placeholder does not enforce process-tree cleanup
after an unclean IDE shutdown.

#### Scenario: A server accepts an owner-process argument
- **WHEN** a pipe entry launches a command with `--owner {pid}` in its arguments
- **THEN** the launched process receives `--owner` followed by HexIDE's process ID
- **AND** no open project is required for that substitution

### Requirement: WebSocket transport direction

The client SHALL support `websocketRole` values `connect` (the default) and `listen` in server
configuration, without changing the transport establishment interface. Listening SHALL accept an
incoming WebSocket at the configured endpoint, use the same JSON-RPC Text-message framing as connecting,
and release the listener on failure, cancellation or disposal.

#### Scenario: Server dials the editor
- **GIVEN** a WebSocket entry with `websocketRole` set to `listen`
- **WHEN** the server opens a WebSocket to its endpoint while the client establishes the transport
- **THEN** the client exchanges JSON-RPC messages over that incoming connection

#### Scenario: Dialling a server on this computer, with a proxy set
- **GIVEN** a proxy set for the computer, by a variable or by the system's own setting
- **WHEN** the client dials a WebSocket endpoint at a loopback address
- **THEN** it dials the server directly, and one at any other address through the proxy

### Requirement: A listening WebSocket accepts only a local, non-browser dial

Because whatever dials a listening endpoint is taken as the language server, the client SHALL listen only
on a loopback endpoint (`localhost`, `127.0.0.1` or `[::1]`) and SHALL refuse any other host before binding.
It SHALL refuse a dial from a non-loopback address, and a dial carrying an `Origin` header, which every
browser sends on a WebSocket handshake and no language server process does, and SHALL go on listening for
the server after a refusal.

#### Scenario: An endpoint off this machine
- **GIVEN** a WebSocket entry with `websocketRole` set to `listen` and an endpoint on `0.0.0.0` or a host name
- **WHEN** the client establishes the transport
- **THEN** nothing is bound and the connection's failure says the endpoint must be on this machine

#### Scenario: A web page dials first
- **GIVEN** a client listening on a loopback endpoint
- **WHEN** a handshake carrying an `Origin` header arrives, and then one without
- **THEN** the first is refused with 403 and the second is accepted as the server

### Requirement: An entry's arguments SHALL be adjustable without replacing it
The configuration SHALL let a user add arguments to an entry by its identifier, apart from the entry, so that an entry whose command the user cannot write can still be adjusted. The arguments SHALL be added to the entry's own, never replace them, and SHALL apply to whichever entry holds the identifier after layering. They SHALL be added in the entry's own form, and a different form SHALL be reported and left out.

#### Scenario: An argument for the bundled server
- **WHEN** the configuration adds arguments for the bundled server's identifier
- **THEN** the bundled server is started with its found command and those arguments

#### Scenario: Arguments in a different form
- **WHEN** an entry's arguments are a command line and the added ones are a list, or the reverse
- **THEN** the entry is left as it was and the problem is reported

#### Scenario: Arguments for no server
- **WHEN** added arguments name an identifier no entry has, or an entry the IDE starts no process for
- **THEN** they are reported and change nothing

### Requirement: Consented workspace artefacts

A server registration MAY declare a workspace-relative artefact path, provider id and provider settings.
The client SHALL resolve providers through an interface and DI registration, and SHALL materialise the
artefact before launching the server. Providers SHALL return content without writing; backend schemas
SHALL remain outside the core artefact service.

**Known limit.** Between the recheck after consent and the replace, a process that can write into the workspace at that moment could
swap a parent folder for a link, and the temporary file and the replace would follow it. .NET offers no handle-relative
file API to close this. It needs a concurrent local writer inside the workspace, which could edit the project's sources
anyway, so it is recorded rather than defended.

#### Scenario: Scoped consent
- **WHEN** an absent or still-owned artefact needs writing
- **THEN** the prompt names the server and local file and offers Allow, Deny and Allow Always
- **AND** Allow covers the server/workspace for the session, Allow Always persists that pair, and Deny launches without writing and logs why
- **AND** a decision covers only the declaration it was asked for: a changed artefact path or provider asks again
- **AND** persistent grants are listed and resettable in Options

#### Scenario: Reaching a grant below the Options viewport
- **WHEN** the grants in Tools → Options → Workspace files extend below the viewport
- **THEN** the page SHALL scroll vertically, including by mouse wheel, so every Reset button can be reached
- **AND** the content SHALL stay within the pane's width so long workspace paths can wrap

#### Scenario: Path and ownership protection
- **WHEN** a declaration is absolute, drive-qualified, escapes via parent segments, or resolves outside the root through links
- **THEN** the client refuses the write
- **WHEN** the project's folder or the artefact's path leads through a link to another computer, other than the share the project was opened from
- **THEN** the client refuses the write without opening the link's target, so on Windows that computer is not contacted
- **WHEN** a file exists whose bytes differ from the client's last recorded write
- **THEN** the client leaves it alone without prompting and launches the server anyway
- **WHEN** the target is a directory, an empty file (as a FIFO or a device presents), or larger than any artefact the client writes
- **THEN** the client treats it as not owned without opening or reading it, leaves it alone, and launches the server anyway
- **AND** a candidate for ownership is hashed through a stream, never read whole

#### Scenario: Atomic and unchanged writes
- **WHEN** generated bytes match the owned target
- **THEN** the client skips the write and preserves its write time
- **WHEN** generated bytes differ
- **THEN** the client writes a temporary file in the same directory and atomically replaces the target, checking ownership under a lock
- **AND** a failure while writing leaves the previous target intact

#### Scenario: Nothing to describe
- **WHEN** a provider returns nothing for a project, such as clangd for a project carrying no C/C++ files
- **THEN** the client neither prompts nor writes
- **AND** it deletes the target only if the target still holds the client's last recorded write, within the same path confinement and ownership lock as a replace
- **AND** it leaves a file whose bytes differ alone, recording why on the server's connection

#### Scenario: A failed or refused write remains visible
- **WHEN** a path is refused, consent denied, a provider throws, a write fails, or an existing foreign file is left alone
- **THEN** the reason is recorded as a local failure note on the server's connection in the protocol inspector
- **AND** the server still launches
- **AND** notes name the configured workspace-relative path and exception type, never the resolved absolute target or exception message, so exports do not expose workspace locations

#### Scenario: Material project changes
- **WHEN** forms, modules or carried files are added, removed or renamed, or references change
- **THEN** the artefact is regenerated after debouncing, subject to the same consent and ownership checks
- **AND** completed artefact writes and removals feed matching watched-file registrations directly (#456)

#### Scenario: Restart on change
- **WHEN** an entry sets `restartOnChange` and a regeneration changes its artefact's bytes, including taking the file back
- **THEN** that server alone is restarted, once for the debounced batch of changes, and its open documents are opened on it again
- **AND** the write before the first launch, an identical regeneration and a refused or denied write restart nothing
- **AND** an entry that doesn't set it is never restarted for its artefact

#### Scenario: Clangd compilation database
- **WHEN** the clangd provider is configured
- **THEN** it emits one compilation command per carried C/C++ file, using configured compiler arguments followed by that file, with its containing directory as working directory
- **AND** it emits nothing for a project carrying no C/C++ files
- **AND** a real clangd test observes diagnostics changing when the generated arguments define HEXIDE_PROBE

#### Scenario: RDCore project descriptor
- **WHEN** the rdcore provider is configured
- **THEN** it emits a `.rdproj` with PascalCase keys, listing every form, module, class and user control as a module by its host path relative to the workspace root
- **AND** it carries the project's references, and its Conditional Compilation Arguments as precompiler constants, none for a line vb6.exe refuses
- **AND** it lists no other files, since RDCore parses every listed file as code
- **AND** it emits nothing for a project with no code files

#### Scenario: RDCore group project references
- **WHEN** a preserved `Reference=*\A` line resolves relative to its `.vbp` to another loaded project's path
- **THEN** the snapshot SHALL carry that project's current name at the line's position among library references
- **AND** the rdcore provider SHALL write only `Name` and `IsProject: true` for it, using format `1.3` unless a configured version overrides it
- **AND** an unmatched project reference SHALL be omitted, while library-only descriptors retain format `1.0` and their existing reference JSON
- **AND** a rename or group membership change SHALL refresh the projection without changing the `.vbp` or the interpreter's reference list (#4899)

#### Scenario: Capability boundaries
- **WHEN** a server declares no artefact
- **THEN** no artefact is generated for it
- **AND** the capability grants neither writes outside the workspace nor writes without consent
- **AND** the public add-in provider contract remains outside this change

### Requirement: Completion capabilities describe current insertion support
The client SHALL declare `textDocument.completion` in initialize with default `insertTextMode: 1`
(asIs), all 25 completion kinds, preselect support, plaintext documentation support, insert/replace
support, snippet support, both insert text modes and the `insertTextMode` list item default.
It SHALL advertise completion resolve for `documentation` and `detail`. It SHALL omit optional
completion capabilities it does not implement, including context support.

#### Scenario: A server inspects completion capabilities
- **WHEN** the client sends initialize
- **THEN** completion declares kind values 1 through 25, preselect support, plaintext documentation and default insertion mode `1`
- **AND** insert/replace and both indentation modes are supported, with only `insertTextMode` advertised as a list item default
- **AND** snippet support is declared, resolve lists only `documentation` and `detail`, and context support is absent

### Requirement: Completion text edits commit together
The editor SHALL apply a completion's TextEdit instead of its insertText or label when provided,
and SHALL otherwise replace the completion segment. It SHALL resolve additionalTextEdits against
the original document and apply all edits as one undo step, placing the caret after the main
insertion. It SHALL refuse the entire commit if an edit is out of bounds, overlaps another edit
or touches protected text.

#### Scenario: A completion also adds a declaration
- **WHEN** an accepted completion replaces a word and adds a declaration earlier in the document
- **THEN** both edits use the original document positions and the caret follows the completed word
- **AND** one undo restores the original document

#### Scenario: An additional edit touches a protected header
- **WHEN** any additional completion edit touches a protected region
- **THEN** neither the main edit nor the additional edits are applied

### Requirement: Completion insert ranges and indentation modes
The editor SHALL apply an InsertReplaceEdit's insert range, preserving text after that range.
Before applying a main edit's range, it SHALL extend the range's end to the caret when the range lies on
the caret's line, starts at or before the request position, and ends at or after the request position
but before the caret, within the word around the caret. It SHALL apply any other range as sent.
It SHALL preserve supplied whitespace under mode 1 (`asIs`), including when no mode is supplied.
Under mode 2 (`adjustIndentation`), it SHALL prefix each later line with the
caret line's leading whitespace up to the caret, preserving that line's own indentation and valid
snippet stops. It SHALL preserve tabs and spaces exactly, without converting either. The item's mode
SHALL override the list's `itemDefaults.insertTextMode`. Additional edits SHALL remain literal.

#### Scenario: Insert completion in the middle of a word
- **WHEN** a completion supplies insert and replace ranges with different ends
- **THEN** the insert range is replaced and the remaining suffix is kept

#### Scenario: An insert range that stops at the request position
- **GIVEN** the code window asked for completion at the start of a typed `tot`
- **WHEN** the chosen item's insert range starts and ends at that word start and Tab commits it
- **THEN** the item replaces `tot` and the line reads `total`, not `totaltot`
- **AND** an insert range that already reaches the caret is applied as sent

#### Scenario: A list supplies indentation mode
- **WHEN** a list defaults to mode 2 and an item has no explicit mode
- **THEN** later inserted lines retain their own indentation after the caret line's leading whitespace
- **AND** an item explicitly requesting mode 1 preserves its supplied whitespace

### Requirement: Numbered completion snippet placeholders
The editor SHALL expand numbered tabstops, placeholder defaults, repeated linked placeholders,
backslash escapes and the final `$0` in completion items with insertTextFormat 2, applying the
item’s indentation mode. It SHALL visit positive tabstops in numeric order, finish at `$0` or the
insertion end, and end linking on Escape. It SHALL refuse unsupported or malformed snippet syntax
before changing the document, including variable transforms. It SHALL expand nested placeholders
and retain their stops through indentation adjustment. Inner edits SHALL update enclosing linked copies;
replacing an outer field SHALL retire its inner stops and copies while retaining other fields.
It SHALL resolve the nine LSP 3.17 `TM_*` variables from the original editor selection, caret and file URI. Unset variables SHALL use their
default or empty text; unknown names without defaults SHALL become editable placeholders after
numbered stops. Unsaved documents SHALL leave file variables unset.
A surviving linked occurrence SHALL become editable when its primary occurrence is retired.
An edit confined to a child or a deletion adjacent to an empty child SHALL preserve that child.
Touching stops SHALL retain independent boundaries, and touching empty copies SHALL mirror once each.
Indentation adjustment SHALL apply to snippet text before resolving variables, preserving multiline
variable values verbatim. `TM_FILENAME_BASE` SHALL retain a leading dot when there is no later extension.
A dollar sign that begins no tabstop or variable SHALL be literal text; an unterminated braced expression
SHALL still refuse the completion.
The editor SHALL cache each numbered field’s rendered value and refuse a snippet exceeding
1,048,576 UTF-16 code units before changing the document.

#### Scenario: Repeated defaults exceed the expansion limit
- **WHEN** nested linked defaults would expand beyond 1,048,576 UTF-16 code units
- **THEN** the completion is refused without changing the document

#### Scenario: A completion repeats a loop variable
- **WHEN** a snippet contains `${1:Item}` followed by `$1` and `${2:c}`
- **THEN** the default Item is selected and editing it changes both occurrences
- **AND** Tab selects c and a further Tab finishes at the final stop

#### Scenario: Nested multiline placeholder
- **WHEN** a snippet contains `${1:If x Then\n  ${2:Foo}}` and requests indentation adjustment
- **THEN** the outer stop spans both lines including the added indentation
- **AND** Tab selects the inner Foo stop

#### Scenario: Variables and unknown names
- **WHEN** a snippet contains `$TM_SELECTED_TEXT`, `${TM_FILENAME:default}` and `$UNKNOWN`
- **THEN** it inserts the original selection, the filename (or default for an unsaved document), and UNKNOWN
- **AND** UNKNOWN is an editable stop

### Requirement: Completion presentation honours server metadata
The editor SHALL request completion at the start of the identifier around the caret, including for
Complete Word, so a server filtering by the preceding word can return the full list for that context (#3340).

The client SHALL sort merged completion items ordinally by `sortText ?? label`, but in a VB6 code window whose items have no
`sortText` by label as in a dictionary, ignoring case, as VB6 does (#9087), and match the whole word around the caret using
`filterText ?? label`, keeping the full list visible. Ignoring case, the editor SHALL prefer an item the whole word matches
ahead of an earlier item the word only starts (#3613), otherwise the first prefix match, preferring a preselected item within each,
and finding no match for an empty or unmatched word. When a typed letter opens the VB6 code window list, the editor
SHALL keep the match available to Tab without selecting it, including when the caret moves. A list opened by
a trigger character or Complete Word SHALL select the match if present. VB6 SP6 opens no list for a bare word.
HexIDE keeps its suggestions and preserves ordinary Space and Enter typing in that case ([#3613](https://github.com/hexide-io/HexIDE/issues/3613)).
With List members as you type off, a typed letter SHALL open no new list, as in VB6
([measured](../../../docs/vb6-fidelity-oracle/complete-word-a-bare-word-and-the-selected-item.md)).
The setting SHALL default to on for every built-in profile and be configurable through `settingsDefaults`
as `listMembersAsYouType`. Letters SHALL still refresh a list opened by a trigger character or Complete Word,
including a request still pending; Auto List Members SHALL continue to gate all completion.
It SHALL show string or MarkupContent documentation with detail as plain text and reuse Object Browser
glyphs for corresponding kinds, using none without a counterpart.
If no item matches the opening word, the editor SHALL retain the server's list for explicit acceptance with Tab.

#### Scenario: Server ranking and selection
- **WHEN** A has sortText `b` and preselect true, and B has sortText `a`, with an empty prefix
- **THEN** B appears before A and neither item is selected

#### Scenario: A whole-word match is selected ahead of an earlier prefix match
- **WHEN** Complete Word opens a list holding `Xor` and `x` in that order for the word `x`
- **THEN** `x` is selected, and Space leaves `x`

#### Scenario: Typing a letter opens completion in the VB6 code window
- **WHEN** List members as you type is on and the user types `tot` and the letter-opened list offers `total`
- **THEN** the list has no selection
- **AND** Space and Enter type through, while Tab accepts `total`
- **AND** the first Down or Up selects `total`

#### Scenario: Letters do not open a list when List members as you type is off
- **WHEN** List members as you type is off and the user types `tot`
- **THEN** no list opens and no completion request is sent
- **AND** with Auto List Members enabled, `.` and Complete Word still open a list
- **AND** typing a letter refreshes that list, including while its request is still pending

#### Scenario: Filter text differs from label
- **WHEN** an item labelled `Display` has filterText `needle` and the user types `nee`
- **THEN** it matches while its displayed label and insertion fallback remain `Display`

#### Scenario: Server replacements do not match the opening word
- **WHEN** the server offers a snippet replacement labelled `zsnip` over the word `M` and no item matches `M`
- **THEN** the item remains available to accept and its snippet fields activate normally

#### Scenario: Requesting within a typed identifier
- **WHEN** the user requests completion with the caret within or after `Ms`
- **THEN** the request position is before `M`
- **AND** after `c.` or `UBound(` with no identifier, the request position remains after the punctuation

### Requirement: Resolve the selected completion item's description

The editor SHALL resolve a selected completion item at most once per list, through the server that
supplied it, when that server advertises `completionProvider.resolveProvider: true`. The request SHALL
preserve opaque `data` when present. The editor SHALL update the still-selected item's tooltip with
returned detail and documentation only. Moving selection or closing the list SHALL cancel the request.
Accepting an item SHALL use its existing insertion data without waiting for resolve.

#### Scenario: Documentation arrives after selection
- **WHEN** the user selects an item and its server resolves it with detail and documentation
- **THEN** the selected item's tooltip shows that detail and documentation
- **AND** insertion still uses the item from the completion list

#### Scenario: The user moves away while resolve is pending
- **WHEN** the selection changes or the list closes before resolve completes
- **THEN** the request is cancelled and a late reply cannot change the tooltip

### Requirement: Completion acceptance keys
In ordinary code the editor SHALL follow the VB6 SP6 measurements linked in issue #3056: Enter accepts
a selected ordinary completion and then commits a new line; Tab accepts without a break; Space accepts and
then types a space; Escape closes without accepting. With no selection, Enter and Space SHALL close
the list and only type their character, while Tab SHALL accept the unselected match if present or the first item,
replacing the whole word including text after the caret. The first Down or Up SHALL highlight the unselected match
if present, otherwise the first item.
Complete Word SHALL immediately insert a unique prefix match without opening a list.
A snippet choice picker's Enter SHALL accept without a line break and keep snippet navigation active.

#### Scenario: Enter after a matching prefix
- **WHEN** Print is selected after `Debug.Pr` and the user presses Enter
- **THEN** the editor contains `Debug.Print` followed by a real new line

#### Scenario: Enter in a snippet choice picker
- **WHEN** the user selects `two` in a snippet choice picker and presses Enter
- **THEN** `two` replaces the placeholder and its linked occurrences, without inserting a line break

### Requirement: VB free text preserves typing
The VB code editor SHALL suppress completion inside apostrophe comments, Rem comments and string
literals, including unfinished literals and doubled quotes, and in continued comments (#3577). This rule
SHALL apply independently of server replies, including replies arriving after the caret enters free text.

#### Scenario: Space after on in a comment
- **WHEN** the user types `' Typed on Wayland` one character at a time and a server offers `On Error`
- **THEN** the document contains exactly the typed text

#### Scenario: String literal text
- **WHEN** the user types words inside a string literal
- **THEN** completion does not replace those words

### Requirement: Completion snippet choices
The editor SHALL expand a numbered choice placeholder to its first value and offer its values in
an editor completion picker when the placeholder is selected. It SHALL decode escaped commas and
pipes within choices, link repeated occurrences, and refuse an unterminated choice before editing.

#### Scenario: A user chooses a snippet value
- **WHEN** a completion contains `${1|one,two,three|} $1`
- **THEN** the editor inserts one in both occurrences and offers one, two and three
- **AND** selecting two replaces both occurrences with two
- **AND** the picker and its named choices appear under the editor in automation dumps and snapshots

#### Scenario: Tab after typing with no completion list open
- **WHEN** the user types in a snippet placeholder and closes the completion list
- **THEN** Tab advances to the next tabstop or final stop

#### Scenario: Tab while a completion list is open
- **WHEN** the user types in a snippet placeholder and leaves the completion list open
- **THEN** Tab accepts the selected completion

### Requirement: Completion SHALL merge within a bounded popup budget
The editor SHALL flush pending document changes before requesting completion, including requests triggered
by letters and advertised trigger characters.

The registry SHALL ask every document claimant concurrently and return when all answer or one
second from the request elapses. It SHALL include only answers received within that budget and SHALL
deduplicate by ordinal label and kind, retaining the complete item from the higher-priority server or the
earlier registration on a tie. Late answers SHALL be dropped, logged at debug level, and recorded in the
protocol inspector as answered after the popup opened. The underlying request SHALL retain its normal
deadline and caller cancellation.

#### Scenario: Typing requests completion before the debounce expires
- **WHEN** a letter or advertised trigger character is typed with a pending document change
- **THEN** the `didChange` carrying that character precedes `textDocument/completion` on the wire

#### Scenario: A server returns a bare completion array
- **WHEN** a completion reply is a `CompletionItem[]` rather than a `CompletionList`
- **THEN** the client SHALL normalize it to a list with `isIncomplete: false` and preserve its items
- **AND** list replies and null replies SHALL continue to provide their items or no items respectively

#### Scenario: Two servers offer the same completion
- **WHEN** two timely answers contain the same label and kind
- **THEN** the higher-priority claimant's item is shown once, with its detail and insertion text
- **AND** registration order breaks equal-priority ties

#### Scenario: One server answers late
- **WHEN** one claimant answers within a second and another answers after it
- **THEN** the timely items are returned at the budget boundary
- **AND** the late answer is recorded and dropped without changing the open list
- **AND** cancellation or timeout without a reply retains its own outcome and is not recorded as a late answer

#### Scenario: Claimants advertise different trigger characters
- **WHEN** the editor receives a character in the union of the document claimants' completion triggers
- **THEN** it requests completion only from claimants advertising that character
- **AND** letters continue to use the ordinary completion route

### Requirement: Project diagnostics panel

The IDE SHALL provide a Diagnostics panel listing current diagnostics across documents with publisher,
severity, source when supplied, document, line and message. It SHALL show counts per severity,
respecting the current-document filter but including hidden severities. It SHALL filter by severity and current document, update when
reports change, and navigate a double-clicked row through the project document resolver.
Document cells SHALL show the loaded member name, or the file name for an outside file, with the full
path only in a tooltip and the URI retained for navigation. Severity cells SHALL use localized singular
names under a dedicated severity header. Headers SHALL fit their localized captions.

#### Scenario: Reports precede opening the panel
- **WHEN** an attached server has reported diagnostics for an unopened workspace document
- **AND** the user opens Tools → Diagnostics
- **THEN** its current diagnostics appear with the publishing server's configured display name

#### Scenario: A publisher replaces or clears its report
- **WHEN** a server replaces or withdraws diagnostics while the panel is open
- **THEN** its rows update without disturbing other publishers' current reports

#### Scenario: Current document while the panel has focus
- **WHEN** the user enables the current-document filter and focuses the Diagnostics panel
- **THEN** the filter retains the last active editor's document

#### Scenario: Navigate to a carried file
- **WHEN** the user double-clicks a row naming a loaded project's carried file
- **THEN** that file opens with the caret at the diagnostic's start position

### Requirement: Inlay hints SHALL render without changing caret columns

The client SHALL declare inlay-hint support and request `textDocument/inlayHint` only from matching servers
advertising `inlayHintProvider`. It SHALL render string or label-part labels inline at their reported
positions, honouring left and right padding, without changing document text or adding caret stops. It SHALL
use only the highest-priority claimant returning nonempty hints, falling back on empty answers. An Editor
General option SHALL hide hints and suppress requests. Edits SHALL clear stale hints and prevent obsolete replies from restoring them.

#### Scenario: An offering server returns a label
- **WHEN** a server offering inlay hints returns a label for an open document
- **THEN** the label appears at its reported position in the read-only text colour
- **AND** the document, undo history and caret columns are unchanged

#### Scenario: Several claimants offer hints
- **WHEN** matching servers return nonempty hints
- **THEN** only the highest-priority answer is shown
- **AND** an empty answer falls back to the next claimant

#### Scenario: Hints are disabled or unsupported
- **WHEN** the user disables inlay hints or no matching server offers them
- **THEN** no hint request is sent and no hints are shown

### Requirement: The bundled server SHALL name closed syntactic blocks

The bundled server SHALL advertise and supply block-end inlay hints from its cached CST for procedures,
multiline If, Do, For, For Each, While, Select Case and With. It SHALL respect the requested range and SHALL
NOT offer binding-dependent parameter-name or inferred-type hints.

#### Scenario: Nested blocks close
- **WHEN** nested blocks close in an open document
- **THEN** each closing line has a hint naming its own opener

#### Scenario: A single-line If occurs
- **WHEN** an If has its body on the same line
- **THEN** it has no block-end hint
### Requirement: Apply multi-document rename answers atomically

The code window SHALL resolve every non-empty rename target to a loaded code member using the
navigation URI rule and check every target before opening any window or writing any buffer.
Only after all targets pass SHALL their windows open. An unresolved URI, read-only member, protected
header or attribute edit, or stale document SHALL refuse the whole
answer and identify the refusing member (or unresolved URI). A stale-version or unsaved-change refusal
SHALL give a localized reason and ask the user to try again, or save and try again, respectively.
A successful rename SHALL return to the source window with the caret at the renamed name (#3047).
Each edited document SHALL receive one independent undo step. The status bar SHALL say “Renamed in N modules”. Empty edit lists SHALL be ignored.

The client SHALL declare `workspace.workspaceEdit.documentChanges: true`, accept text document edits,
and refuse resource operations without applying text edits. `documentChanges` SHALL take precedence
over `changes`; servers sending `changes` SHALL remain supported. A versioned edit for a document
already opened to the answering server SHALL match the last version sent and have no newer unsent
changes. An unversioned edit (`changes` or a null-version `TextDocumentEdit`) to an open
document SHALL compare its buffer with the answering connection’s snapshot when the producing request
was sent. For server-initiated `workspace/applyEdit`, the baseline SHALL be the snapshot taken when
the oldest unanswered user command on that connection was sent, never the latest `didChange`.
With no unanswered user command, the client SHALL refuse the edit, including targets with unsaved changes.
Unsaved changes alone SHALL NOT refuse an authorized edit; a buffer changed since that baseline SHALL
refuse the whole edit with the existing changed-target wording, including when undo restores identical
text at a newer document version.
A document never opened to that server SHALL require no unsaved member changes, since those edits
describe the file on disk. The server can have read that file in another encoding, so its columns can be
for another text (#9334). There, each place that a rename changes SHALL hold the old name, a part of it
or a longer name with it, whole, and any other edit SHALL have no letter beyond ASCII before either of its
ends in the line. Otherwise the whole edit SHALL be refused, and the reason SHALL say to open the document
and try again. Rename previews and change annotations are outside
this requirement (#1024).

#### Scenario: Consecutive unversioned edits to an unsaved open target
- **WHEN** two unversioned server edits target an open buffer, each against the content sent to that server
- **THEN** both apply without a save between them
- **AND** typing after the producing request was sent refuses its edit with the changed-target wording,
  even if the typing has already reached the server via `didChange`

#### Scenario: Overlapping commands use the oldest baseline
- **WHEN** an unversioned workspace edit arrives while multiple user commands on its connection are unanswered
- **THEN** the target is checked against the oldest command's snapshot
- **AND** a newer command cannot authorize an edit computed before intervening typing

#### Scenario: Unsolicited edit to an unsaved target
- **WHEN** an unversioned workspace edit targets an unsaved buffer with no unanswered user command
- **THEN** the edit is refused and the buffer remains unchanged

#### Scenario: Rename reaches two open modules
- **WHEN** a rename answer edits two loaded, writable modules at their current versions
- **THEN** both buffers change and one undo in each reverts only that module
- **AND** the status bar reports two modules

#### Scenario: Rename reaches a closed clean member
- **WHEN** a rename edits a loaded member whose window is closed and which has no unsaved changes
- **THEN** its window opens, its edits apply, and its undo reverts them

#### Scenario: A closed member that the server has read in another encoding
- **WHEN** a rename edits a line of a closed member in UTF-8 without a byte-order mark, after an accented letter that the
  IDE reads as two in the host's code page
- **THEN** no window opens and no buffer changes, in this member or in another one of the same answer
- **AND** the refusal names the member and says to open it and try again

#### Scenario: A target refuses the rename
- **WHEN** any target is unresolved, read-only, stale, or has a protected edit
- **OR** a target edited against disk has unsaved changes
- **THEN** no window opens, no buffer changes, and the refusal identifies that target
- **AND** a stale-version or unsaved-change refusal explains the reason and next action in the IDE language

#### Scenario: Another document has no edits
- **WHEN** the answer edits the current document and has only empty lists for other documents
- **THEN** the current document's edits follow the usual single-document rename checks


### Requirement: Signature parameter label unions

The client SHALL accept signature-help parameter labels as strings or UTF-16 offset pairs into the
signature label. The popup SHALL use the exact offset range for highlighting and parameter text.
The header SHALL preserve the signature label verbatim and show only the active parameter range in bold,
keeping the label's own optional-parameter brackets (#2632).
String labels SHALL retain first-match highlighting; an out-of-bounds offset SHALL produce no highlight.
A reply that fails deferred result deserialization SHALL be recorded as Failed with an answer-dropped
explanation, retaining any captured reply body.

#### Scenario: Offset parameter label
- **WHEN** a server answers signature help with a parameter label `[start, end]`
- **THEN** the popup highlights that range of the signature and displays its text with the parameter documentation

#### Scenario: Unreadable result
- **WHEN** a received reply fails deferred result deserialization
- **THEN** the connection record marks the exchange Failed with an answer-dropped explanation
- **AND** any captured reply body remains available

### Requirement: Semantic tokens SHALL overlay lexical colours
The client SHALL declare relative, full semantic token requests with the standard token types and modifiers,
and without overlapping or multiline tokens. It SHALL ask only the highest-priority document claimant that
advertises full semantic tokens, decoding against that claimant's legend. Editors SHALL ask on attachment,
500 ms after changes, and when the server state changes. Tokens SHALL override lexical foreground colours
only on their ranges; read-only region and diagnostic colours SHALL retain their precedence.

An empty or failed answer SHALL leave lexical colouring, log once per document on that connection, and
permit the next change to ask again. Invalid ranges SHALL be discarded. Responses for an earlier document
version or detached view SHALL NOT be applied. Range requests are not supported.

The client SHALL declare full delta support and retain the last result ID and data per document per
connection. If the server advertises `full.delta` and a previous result ID is held, it SHALL request
`textDocument/semanticTokens/full/delta` with that ID. Delta edits SHALL index the previous array; a full
reply SHALL replace the held array. A failed delta or out-of-range edit SHALL clear the held result,
log once and fall back to a full request. Close, reopen, reconnect, server restart and errors SHALL clear
held results. Callers SHALL continue to receive the complete array.

Content Modified (`-32801`) replies SHALL retry with exponential backoff from 250 ms to a 4-second cap,
without spending the per-document warning. Cancellation, a changed or closed document, or a changed
connection SHALL stop the retry.

#### Scenario: A semantic answer was overtaken
- **WHEN** a full or delta semantic-token request receives Content Modified
- **THEN** the client asks again without requiring an edit
- **AND** applies the eventual successful answer if the request is still current

#### Scenario: A delta updates several parts of the array
- **WHEN** the server returns several edits against the previous result
- **THEN** each edit uses the original array indices, including deletion-only edits and insertion at its end
- **AND** the reply's result ID is used by the next delta request

#### Scenario: A delta cannot be applied
- **WHEN** a delta edit lies outside the previous array
- **THEN** the client discards that result and requests full tokens

#### Scenario: A server colours a name differently from the lexical rules
- **WHEN** a full response classifies a range as a class
- **THEN** that range uses the theme's type colour
- **AND** uncovered text keeps its lexical colour

#### Scenario: Analysis is not ready
- **WHEN** a full request fails
- **THEN** the editor keeps lexical colouring
- **AND** a later edit schedules another full request

### Requirement: Initialize UI locale

The client SHALL send `initialize.locale` as the resolved Options Language setting's BCP 47 tag,
using the same system-language resolution as the IDE and `en` for either pseudo-locale.
The client SHALL read the locale at each handshake and SHALL NOT restart servers automatically
when the UI language changes.

#### Scenario: Language changes between connections
- **WHEN** the UI language changes while a server is connected
- **THEN** the existing connection stays open
- **AND** the next connection's initialize request carries the newly resolved locale

### Requirement: Existing outside sources contribute initial workspace folders
At initialization, the client SHALL include each loaded project's folder before any existing outside
source folders contributed by that project. It SHALL deduplicate folders by full host path and SHALL
keep one project per `.vbp`, irrespective of the folders its sources occupy. Missing source files SHALL
NOT contribute folders. Connections SHALL send deduplicated added and removed folders
to servers declaring `workspace.workspaceFolders.changeNotifications` as true or a string.
The notification SHALL precede project import on the same debounced trigger; unchanged folders SHALL
produce no notification.

#### Scenario: A listed source lives beside the project directory
- **GIVEN** a project in `App` lists an existing module in sibling directory `Shared`
- **WHEN** a language server initializes
- **THEN** its workspace folders include `App` followed by `Shared`
- **AND** the module remains part of the listing project

#### Scenario: A membership change adds an outside folder
- **WHEN** a project-import connection's project gains a source in a new outside folder
- **THEN** its opted-in server receives one folder-change notification before the debounced import
- **AND** removing that source removes only the outside folder when no other source needs it

### Requirement: Project-import declarations SHALL be validated independently of server startup

The configuration loader SHALL recognise a `projectImport` object containing a non-empty command and a
JSON arguments array. Invalid declarations SHALL report configuration problems without rejecting the
server entry. Valid declarations SHALL be retained for runtime dispatch.

#### Scenario: An import declaration omits its argument array

- **WHEN** an entry declares `projectImport` with a command but no arguments array
- **THEN** the loader reports the invalid `projectImport.arguments` field and retains the server entry

#### Scenario: A valid import declaration is retained

- **WHEN** an entry declares a non-empty import command and an arguments array
- **THEN** the loader recognises the declaration without an ignored-field warning

### Requirement: Project-import templates SHALL preserve JSON values

The template model SHALL substitute string values exactly equal to `{uri}` or `{text}` recursively in
objects and arrays. It SHALL preserve property names, other string values, and non-string scalar types.
Substituted values SHALL be JSON-escaped and SHALL NOT be interpreted as templates again.

#### Scenario: Unsaved project text contains a placeholder token

- **WHEN** a template's `{text}` value is expanded with project text containing `{uri}`
- **THEN** the resulting text retains that token literally, along with its original quotes and line endings

### Requirement: Declared project imports SHALL replace generated artefacts

On a registry-started connection after initialization, and on the workspace artefact service's
debounced project-change trigger, the client SHALL call each declared import command with the first loaded
project's saved URI and in-memory project text in each resolved folder. The command MUST be advertised by the server. An importing entry SHALL skip workspace
artefact regeneration. If it also declares `workspaceArtifact`, the client SHALL seed the artefact before
launch for the first loaded project in each resolved folder, subject to the normal consent and confinement
checks. It MUST write through a temporary file in the same folder and move without overwrite, leaving any
existing target untouched and deleting the temporary file. It MUST NOT record ownership of the seed.
A seed failure SHALL be noted without preventing launch. Reply notes SHALL reach the server log used for `window/logMessage`; object
notes SHALL use their `message` text. Failures or unavailable saved paths
SHALL be reported as configuration problems without disabling the connection.

#### Scenario: First open seeds a descriptor before launch

- **GIVEN** an entry declaring both an artefact and project import, and consent to write
- **WHEN** the registry starts the server
- **THEN** a missing artefact is written before launch without taking ownership
- **AND** an existing file is left byte for byte unchanged, without asking consent
- **AND** the import still runs after initialization

#### Scenario: A seed fails

- **WHEN** writing the seed fails
- **THEN** the failure is noted and the server still starts

#### Scenario: Project membership changes before saving
- **WHEN** a module is removed from a saved project's in-memory membership
- **THEN** the debounced import sends the current project serialization without writing the `.vbp`

### Requirement: Imports SHALL refresh open-document diagnostics until the server does

After a successful import, the client SHALL invalidate previous diagnostic result identifiers and
re-pull open documents. Once that connection receives `workspace/diagnostic/refresh`, the import
fallback SHALL cease for that connection alone and the ordinary server-requested refresh handler SHALL
remain responsible. The client SHALL declare `workspace.diagnostics.refreshSupport: true` during
initialization.

#### Scenario: The server starts issuing refresh requests
- **WHEN** a connected importing server requests diagnostic refresh
- **THEN** subsequent imports do not add a duplicate diagnostic pull

#### Scenario: Another server refreshes
- **WHEN** one connection requests diagnostic refresh
- **THEN** a different connection continues re-pulling open documents after its imports
### Requirement: Explicit file-operation senders SHALL respect server filters
The connection's explicit create, rename and delete notification entry points SHALL send only disk-file
URIs selected by the corresponding `workspace.fileOperations` registration filters. Filters SHALL
respect scheme, glob, file/folder kind and case options. Rename SHALL match either the old or new URI.
A missing registration or an empty matching batch SHALL send no notification.

The client SHALL advertise support for the three notifications in initialize. The registry SHALL route
file operations to every running connection whose operation filter matches, independently of document
language claims. Entries with `workspaceArtifact` and no `projectImport` SHALL receive no file-operation
notifications: HexIDE's generated artefact describes their project. An entry without `workspaceArtifact`,
or with `projectImport` replacing generation, SHALL remain eligible for matching notifications.
File operations SHALL NOT start a server.

Successful first saves and Save As writes to a new destination SHALL report creation after the bytes
reach disk. Overwriting an existing file SHALL NOT report creation. Temporary Make EXE copies SHALL NOT
report file operations. Save As retains the original, so it SHALL NOT report a rename. Explorer name
changes and removal without disk deletion SHALL NOT report file operations.

No explorer operation renames or deletes a file on disk, so the client sends no `didRenameFiles` or
`didDeleteFiles` today: names and membership change without touching the disk.

#### Scenario: A server requests only Basic modules
- **GIVEN** a server registers `didCreate` with a `file` scheme and `**/*.bas` file pattern
- **WHEN** the connection is explicitly told about a created `.bas` and `.frm` file
- **THEN** one `workspace/didCreateFiles` notification contains only the `.bas` URI

#### Scenario: A server has no delete registration
- **WHEN** the connection is explicitly told about a deleted file
- **THEN** no `workspace/didDeleteFiles` notification is sent

#### Scenario: Save As creates a file
- **GIVEN** a saved module and a destination that does not exist
- **WHEN** Save As successfully writes the destination
- **THEN** matching running servers receive creation of the destination
- **AND** the original file remains and no rename is reported

#### Scenario: A first save creates a form
- **WHEN** a new form is successfully written for the first time
- **THEN** matching running servers receive creation of its disk URI
- **AND** saving it again reports no file creation

#### Scenario: HexIDE generates the server's workspace artefact
- **GIVEN** a running server with `workspaceArtifact`, no `projectImport` and matching file-operation filters
- **WHEN** a file is created, renamed or deleted
- **THEN** the server receives no file-operation notification

#### Scenario: Project import replaces workspace artefact generation
- **GIVEN** a running server declaring both `workspaceArtifact` and `projectImport`, with matching file-operation filters
- **WHEN** a file is created, renamed or deleted
- **THEN** the server receives the corresponding notification

#### Scenario: The server owns its workspace artefact
- **GIVEN** a running server without `workspaceArtifact` and with matching file-operation filters
- **WHEN** a file is created, renamed or deleted
- **THEN** the server receives the corresponding notification

### Requirement: Cancel superseded background work before document changes

Before sending a document's didChange, the client SHALL cancel its outstanding diagnostic pulls,
full semantic-token requests and folding requests through the LSP cancellation strategy, and SHALL
send their cancellation notifications before the change notification. User requests and requests for
other documents SHALL remain outstanding. A fresh diagnostic pull SHALL follow the change; editor
refreshes SHALL request tokens and folds for the changed text.

#### Scenario: Editing while analysis is pending
- **WHEN** diagnostic, semantic-token or folding requests for a document are outstanding at a change
- **THEN** their $/cancelRequest frames precede that document's didChange
- **AND** pending hover or completion requests and requests for other documents are not cancelled
- **AND** a fresh diagnostic pull follows didChange

### Requirement: Server publications SHALL respect renamed document URIs

After the client closes a document for a rename, it SHALL evict its cached analysis and ignore server
diagnostic publications for that URI until the document is reopened, using `LspDocumentUri.Comparer` for URI identity. This
SHALL apply to empty and non-empty diagnostic sets and SHALL NOT exclude workspace documents
that have never been renamed away. Ordinary closes SHALL retain cached analysis and SHALL NOT
suppress subsequent server publications.

#### Scenario: A server publishes diagnostics after a rename close
- **WHEN** a server publishes diagnostics for a URI after its rename close
- **THEN** the publication does not restore that URI to the automation diagnostics cache or registry ledger

#### Scenario: A renamed-away URI is reopened
- **WHEN** the same URI is reopened and the server publishes diagnostics
- **THEN** the publication is accepted again, including an empty set representing a clean document

#### Scenario: An ordinary editor close
- **WHEN** a document is closed without a rename
- **THEN** its cached analysis remains
- **AND** later server publications still update the cache and reach registry subscribers

### Requirement: Readable and current server cards

The Language & Debug Servers view SHALL size each card's label column to its contents,
keep the values aligned with a gap, and refresh state ages once per second while visible.
Its age timer SHALL stop when the view is hidden or detached. A live IDE language change SHALL
refresh status, connect-chain stages, age and empty-output text, and remeasure each label column
to the new widest label. Age seconds, minutes and hours SHALL use localized range formats.
Connect-chain elapsed times SHALL use a localized millisecond format and follow live language changes;
their digit grouping SHALL continue to use the process culture.

#### Scenario: A long label and an idle running server

- **WHEN** a server card is shown with a long translated label and no registry events arrive
- **THEN** the label and value SHALL remain separately readable and the displayed age SHALL advance

#### Scenario: Switching a server card from English to Bulgarian and back

- **WHEN** the IDE language changes from English to Bulgarian and back while the card stays open
- **THEN** status, stages, stage elapsed-time units and age SHALL follow the active language immediately
- **AND** the label column SHALL return to its English width

### Requirement: Code lens resolution SHALL be requested separately from discovery

The client SHALL fetch code lenses without resolving them. It SHALL expose per-lens resolution with
cancellation and retain the issuing connection when gathering results from multiple servers. The
registry SHALL refuse lenses for which it has no issuing connection. Complete lenses SHALL require no
resolve request, and a server without resolve support SHALL receive none.

#### Scenario: A caller needs ten commands from fifty lenses

- **WHEN** a server returns fifty unresolved lenses and the caller requests resolution for ten
- **THEN** fetching SHALL send no `codeLens/resolve` requests and resolution SHALL send ten

#### Scenario: Equal lenses from different servers

- **WHEN** two servers return lenses with equal ranges and data
- **THEN** each lens SHALL resolve on its own issuing connection
- **AND** a copied lens without provenance SHALL send no request

### Requirement: The complete server list is scrollable

The Language & Debug Servers view SHALL allow all content to scroll fully into its viewport at 100% and 150% display scaling.

#### Scenario: Scrolling to the last server card

- **WHEN** configuration problems and server cards make the view taller than its viewport
- **AND** the user scrolls to the end
- **THEN** the end of the last card SHALL be inside the viewport

### Requirement: What is wrong with the servers is said where a person looks

The view SHALL list configuration problems, with the restart note, above everything else in it, and each problem once, naming the entry
it concerns where there is one (#8539). A command or an address that is new to HexIDE, and an entry that is switched off, are no
problems: the view SHALL list them after its last card, without that heading.
While the document in front has a file extension that a language server with the state Failed claims, the status bar SHALL name that
server and say that it couldn't start. Where several failed, it SHALL name the one the registry would pick first. Choosing it SHALL
open the view with that server's card at the top.

#### Scenario: A server for this file couldn't start

- **WHEN** a Markdown file is in front and its only language server has failed
- **THEN** the status bar names the server and says that it couldn't start
- **AND** it no longer does once a file the server doesn't claim is in front, or the server runs after a restart

#### Scenario: One mistake in the configuration file

- **WHEN** the file can't be read as JSON
- **THEN** the view's first entry is that problem, listed once

#### Scenario: The window on a first start

- **WHEN** no configuration file exists and HexIDE's own server is starting for the first time
- **THEN** no configuration problem is listed
- **AND** the command of that server is named after the last card

### Requirement: Server-requested project document navigation

The client SHALL declare `window.showDocument.support: true` and answer `window/showDocument`
with `{ success }`. A URI naming a loaded member by `EditorService.NavigateTo`'s rule SHALL open
its code or carried-file editor, apply the supplied selection, and take focus only when requested.
A non-external URI naming no loaded member SHALL answer `success: false` without opening or prompting.

#### Scenario: A server selects a range in a module

- **WHEN** a server requests a loaded module with a selection and `takeFocus: true`
- **THEN** its code window opens, receives focus, and selects the requested range
- **AND** the response contains `success: true`

#### Scenario: Navigation without taking focus

- **WHEN** a loaded member is requested without `takeFocus: true`
- **THEN** its editor opens and applies the selection without changing the focused document

#### Scenario: Unknown project URI

- **WHEN** a non-external request names no loaded member
- **THEN** the response contains `success: false` and nothing opens or prompts

### Requirement: External document navigation requires consent

External requests SHALL ask every time in the shared server-question queue, under the server's display
name and with the full URI, escaped as it is launched and with its host in ASCII. They SHALL wait out a running program or another modal without blocking
messages. No SHALL receive initial focus, so Enter and Escape decline.
Only Yes SHALL launch the URI through the system launcher. The answer SHALL be true only
when launched; No, dismissal, invalid URI or launch failure SHALL answer false. Only `http`, `https` and
`mailto` URIs SHALL be offered; any other scheme, such as `file:` naming a program, and any URI whose host is not
a valid name, SHALL be refused with `success: false` without asking or launching.

#### Scenario: External navigation requires consent each time

- **WHEN** a server requests an external URI
- **THEN** a queued IDE message box shows the full URI with Yes and No actions
- **AND** No is initially focused; Enter, Escape or dismissal returns `success: false` without launching anything
- **AND** Yes invokes the system launcher and returns its success
- **AND** requesting the same URI again asks again

#### Scenario: An address that hides part of itself

- **WHEN** a server requests an external URI holding a line break, or a character that hides or reorders text
- **THEN** the question shows it as an escape, on one line

#### Scenario: A host that looks like another

- **WHEN** a server requests an external URI whose host has a letter that isn't ASCII, such as a Cyrillic one
- **THEN** the question shows the host's ASCII form, starting `xn--`

#### Scenario: Only web and mail links are offered

- **WHEN** a server requests an external `file:` URI, or any scheme other than `http`, `https` or `mailto`
- **THEN** no question is asked and nothing is launched
- **AND** the answer is `success: false`

### Requirement: Server workspace edits require a running user command

The client SHALL declare `workspace.applyEdit: true` alongside `workspaceEdit.documentChanges`.
The shared command sender SHALL track unanswered user-started commands per server. Only while one
is running SHALL `workspace/applyEdit` use the workspace edit applier. Otherwise it SHALL answer
`applied: false` with a `failureReason` explaining the user-command rule and change nothing.
Internal project imports SHALL NOT authorize server edits.
Every refused server edit SHALL also show its failure reason in the status bar, including unsolicited
requests and requests during a lens, code-action command or direct execute command.
Client-generated refusal text SHALL be displayed in the selected IDE language; localization SHALL
remain in the IDE layer. All refusals, including changed targets, SHALL use a localized form stating
that the server edit was not applied, rather than the server-message prefix. A client-only flag SHALL
identify these refusals without comparing their text. The wire reply MAY retain its English failure reason.
Applying a server workspace edit SHALL preserve the active document tab, keyboard focus and the
originating code window's caret, without activating target tabs.

#### Scenario: A lens command requests an edit before answering

- **WHEN** the user runs a code lens command and its server requests an edit before answering
- **THEN** the checked edit applies with independent undo per document and answers `applied: true`
- **AND** the tab active before the edit remains active, with keyboard focus and its caret preserved

#### Scenario: Unsolicited or late edits

- **WHEN** a server requests edits without its own unanswered user command, including after its answer
- **THEN** no buffer changes and it receives `applied: false` with a `failureReason`
- **AND** a command running on another connection does not authorize it
- **AND** the refusal reason is shown in the status bar

### Requirement: Server workspace edits share rename checks

The applier SHALL preflight all documents using the requesting connection's latest sent versions for
versioned edits and its oldest unanswered user command's snapshot for unversioned edits. It SHALL
refuse changes since the applicable baseline and protected or read-only regions, and apply all edits or none.
A refusal SHALL return `applied: false` with the applier's text as `failureReason`.
Success SHALL return `applied: true` with one undo step per document. Both edit representations
SHALL be supported; resource operations SHALL remain refused.
Open code windows and open carried text files SHALL retain the edits unsaved and report their modified
state through the tab's `*`, `get_document_tabs.isModified` and the editor's available Save command.
Undo SHALL restore each document's complete previous text and Redo SHALL reapply its edits.
A loaded code member without an open window SHALL open with the edit applied and unsaved, without
writing its disk file. Closed carried files and targets outside the loaded code members SHALL remain refused.

#### Scenario: A checked workspace edit succeeds

- **WHEN** an authorized edit passes every document's checks
- **THEN** all edits apply, with one independent undo step per document, and the response is `applied: true`

#### Scenario: An open carried file receives a server edit

- **WHEN** an authorized edit targets an open carried text file, alone or alongside code windows
- **THEN** each target receives its own single undo step with Redo and is marked modified
- **AND** no disk file is written

#### Scenario: A closed code member receives a server edit

- **WHEN** an authorized edit targets a loaded code member whose window is closed
- **THEN** its window opens with the edit applied and marked modified, and its disk file is unchanged

#### Scenario: A guarded target refuses the whole edit

- **WHEN** an authorized edit reaches a code header or another guarded run
- **THEN** all buffers remain unchanged and a nonempty `failureReason` accompanies `applied: false`

#### Scenario: One stale document refuses the whole edit

- **WHEN** an authorized edit includes a stale document version
- **THEN** all buffers remain unchanged and the refusal text is returned as `failureReason`

### Requirement: Implementation and type definition navigation

The client SHALL declare implementation and typeDefinition capabilities with linkSupport and SHALL offer
Go to Implementation and Go to Type Definition in the View and code context menus, with keymap entries
and no default gestures. Each command MUST be enabled only when a running server for that document
advertises its corresponding provider. HexIDE SHALL display only the server's answer.

The View menu SHALL use separate localized bare-noun labels for Implementation and Type Definition.
The four navigation entries (Definition, Implementation, Type Definition and Declaration) SHALL have
four distinct access keys within each menu in every shipped Latin-script pack. Access keys MAY be shared
with other menu entries. Context labels SHALL use consistent navigation phrasing within each pack (#3096).

#### Scenario: Navigate to a server answer
- **WHEN** a capable server answers either request with a Location, Location array or LocationLink array
- **THEN** one result navigates directly to its selection range and several populate the Find References pane

#### Scenario: Independent providers
- **WHEN** the document's servers advertise only one provider
- **THEN** only that command is enabled and no request is sent for the other

### Requirement: Code lens sessions bound resolution to the viewport

The client SHALL provide a document lens session that resolves only lenses whose starting lines are in
its supplied zero-based viewport. Leaving the viewport SHALL cancel pending resolution, and late replies
from cancelled resolution or superseded discovery SHALL NOT replace the current lenses. Complete lenses
SHALL NOT be resolved again. Disposing a session SHALL cancel its work and detach refresh subscriptions.
The code window SHALL supply the viewport. Lens discovery after edits SHALL follow the same document
change debounce as diagnostics pull, rather than the folding pause. Old lenses SHALL remain drawn until
the replacement answer arrives; only the new viewport SHALL be resolved.

#### Scenario: Ten visible members among fifty

- **WHEN** discovery returns fifty unresolved lenses and the supplied viewport contains ten
- **THEN** the session SHALL request only those ten resolutions
- **AND** scrolling SHALL request newly visible lenses without resolving completed ones again

#### Scenario: Typing settles once

- **WHEN** a burst of edits is synchronized after the diagnostics debounce
- **THEN** the document SHALL request lenses once after sending the change
- **AND** rebuilding its view without editing SHALL NOT request lenses again

### Requirement: Code lens visibility is an editor setting

Options SHALL offer a localized Show code lenses toggle beside inlay hints, enabled by default and
persisted with editor settings. Disabling it SHALL remove lens lines and cancel discovery and resolution;
no lens requests SHALL be sent while disabled, including server refresh. Enabling it SHALL rediscover lenses.

#### Scenario: Toggle lenses without reopening the editor

- **WHEN** the user disables code lenses
- **THEN** the open editor SHALL remove its lens rows immediately
- **AND** enabling them again SHALL request and display fresh lenses

### Requirement: Code lens actions are reachable from the keyboard

The keymap SHALL expose RunCodeLensCommand with no default gesture. Its context-menu entry SHALL be
enabled only when a resolved lens sits on the caret's line. It SHALL run the single lens or offer the
line's commands in a keyboard-accessible list when several exist, using the same handler as a click.

#### Scenario: Show references from a lens without a pointer

- **WHEN** the user runs the lens command on a line with a show-references lens
- **THEN** the existing Find References pane SHALL receive its locations without a references request

### Requirement: Workspace code lens refresh invalidates lens sessions

The client SHALL declare `workspace.codeLens.refreshSupport: true`, answer parameterless
`workspace/codeLens/refresh` with null, and notify consumers with the issuing connection as sender.
Active lens sessions SHALL discover their lenses again on that notification. Suspended sessions SHALL
mark their answers stale and defer discovery until a view resumes them.

#### Scenario: A server invalidates its lenses

- **WHEN** a server sends `workspace/codeLens/refresh` without params
- **THEN** the client SHALL answer null and its active lens sessions SHALL fetch fresh lenses
- **AND** a registry SHALL retain the originating connection in the notification

### Requirement: Code window lenses are visual actions above member lines

The code window SHALL draw each resolved lens above its range in the editor font, smaller and dimmed.
Lens space SHALL add no document characters, selection content, caret stops or line numbers.
Selection and current-line highlighting SHALL leave lens rows on the editor background, including at
150% display scaling. The view
SHALL supply its visible lines to the lens session on scrolling and suspend new work on detach.
The document SHALL own the session until disposal, retaining pending requests and completed answers
across reattachment. Re-docking alone SHALL NOT rediscover lenses; edits SHALL refetch after debounce.
Clicking a lens SHALL execute a server-declared command through the command router. The command
`editor.action.showReferences` SHALL instead fill the existing Find References
pane from its third argument without sending a references request. Unknown commands SHALL do nothing
and be logged once per command.

#### Scenario: Lens space follows the editor font metrics

- **GIVEN** a resolved lens in a code window
- **WHEN** the editor lays out its member line
- **THEN** the entire lens row SHALL fit above the member text, within one device pixel of layout rounding
- **AND** this placement SHALL hold with both the editor font and a platform fallback font

#### Scenario: A reference-count lens is clicked

- **GIVEN** a resolved show-references lens above a member
- **WHEN** the user clicks its label
- **THEN** the existing Find References pane SHALL show its supplied locations
- **AND** the document text and numbered lines SHALL remain unchanged
- **AND** no `textDocument/references` request SHALL be sent

### Requirement: Diagnostic and highlight ranges follow document edits

The editor SHALL anchor diagnostic underlines, diagnostic text colouring and document-highlight
boxes to its document so that edits before a range move it with the code without waiting for a
replacement server response (#512).

#### Scenario: A designer replaces a form header

- **GIVEN** a diagnostic or document highlight is drawn over code below the form header
- **WHEN** a designer edit replaces the header with a longer or shorter header
- **THEN** the drawn range moves with that code immediately
- **AND** no new diagnostic publication or document-highlight response is needed

### Requirement: On-type formatting protocol seam selects one trigger owner

The client SHALL expose a query and a request for a document URI and typed character. It SHALL send
`textDocument/onTypeFormatting` only to the highest-priority running document claimant declaring that
character in `documentOnTypeFormattingProvider.firstTriggerCharacter` or `moreTriggerCharacter`.
The request SHALL carry the post-typing position and formatting options, return the server's text edits,
and cancel after a 250 ms budget. It SHALL return null for timeout or failure, and an empty edit array
for a successful empty or null server answer.

#### Scenario: A higher-priority server declares a different character

- **WHEN** the first claimant declares only `;` and two lower claimants declare newline
- **AND** the caller requests on-type formatting for newline
- **THEN** only the higher-priority of the two newline claimants receives the request

#### Scenario: The selected server does not answer

- **WHEN** the on-type formatting request exhausts its budget
- **THEN** the client sends `$/cancelRequest` for that request and returns null

### Requirement: Edit language-server definitions through a field form
The Language & Debug Servers window SHALL offer Add and Edit for user entries and Customize for bundled
entries. The form SHALL cover every documented entry field, validate while typing with the configuration
loader, and show the full command, arguments, environment and resolved pipe placeholders before saving.
Unresolved workspace placeholders SHALL remain visible with an explanation. Saving SHALL count the
command identity as seen. The form SHALL NOT start a process.

Saving SHALL patch only the changed values of that entry, preserving unrelated entries, unknown fields
and comments. Customize SHALL write only changed fields and the bundled id. An existing entry id SHALL
be read-only. A file changed since the form opened SHALL NOT be overwritten.
Invalid JSON SHALL name the field using its displayed label. Untouched customized fields SHALL inherit;
clearing a populated field SHALL write explicit null. The help text SHALL explain both.
New entries SHALL put each property on its own line, matching surrounding indentation, with id first
and the rest in documentation order. New fields in existing entries SHALL also use their own lines,
surrounding indentation and documentation order. New entries SHALL use inline arrays when neighboring
entries use inline arrays. JSON field errors SHALL report 1-based lines and character columns.
The form SHALL offer dropdowns for transport, pipeRole, websocketRole, tcpRole and trace, containing the
documented values plus an empty choice. Existing unrecognized values SHALL remain selected and be
reported as problems. Only fields used by the selected transport SHALL be visible; hiding a field SHALL
NOT clear its value.

#### Scenario: Change transport without losing connection settings
- **WHEN** a user changes a pipe entry to stdio
- **THEN** pipeName and pipeRole are hidden and their stored values remain unchanged
- **AND** selecting pipe again shows the retained values

#### Scenario: Edit in a short tool pane
- **WHEN** Add, Edit or Customize opens a form taller than the tool pane
- **THEN** the first field receives focus and is brought into view
- **AND** only the fields scroll, keeping problems, command preview and Save visible

#### Scenario: Customize a bundled server
- **WHEN** the user changes only its arguments and saves
- **THEN** the user entry contains only its id and arguments
- **AND** other fields continue to inherit through the existing layering rules

#### Scenario: Edit a file with comments and unknown fields
- **WHEN** a user changes one command
- **THEN** only that command value changes in the file
- **AND** saving remembers the command identity including arguments and environment

#### Scenario: A hand edit races the form
- **WHEN** the file changes after the form opens
- **THEN** saving asks the user to reopen the form and leaves the hand edit untouched

### Requirement: TCP language-server transport

The client SHALL accept `transport: "tcp"` with a `tcp://host:port` endpoint and `tcpRole`
`connect` (default) or `listen`, using Content-Length framed JSON-RPC in both directions.
Listen SHALL bind IPv4 loopback for `localhost`, and SHALL otherwise require a loopback IP literal
(`127.0.0.0/8` or `[::1]`); any other bind address SHALL be refused during configuration loading and by
the transport, as a WebSocket listener's is, because whatever dials in first is taken as the server (#5465).
Listener port 0 SHALL allocate an OS-selected port; connect SHALL require
a nonzero port. Invalid endpoints and roles SHALL be rejected during configuration loading.
The transport SHALL support the pipe launch fields and workspace placeholders, with `{host}`
and `{port}` providing the host and actual port. A listener SHALL bind before launching its child.
External servers SHALL remain running on disconnect; launched servers SHALL be owned, observed
and stopped by the transport, and SHALL NOT auto-reconnect. Connection failures SHALL name
the host and port. The transport inventory test SHALL enumerate all four supported transports.

#### Scenario: Connect to a running language server

- **GIVEN** a TCP server listening on a configured endpoint
- **WHEN** the client establishes the connection
- **THEN** initialize requests and responses cross the socket with Content-Length framing

#### Scenario: Launch a server that dials the IDE

- **GIVEN** a TCP listen entry at `tcp://localhost:0` with a command using `{port}`
- **WHEN** the connection starts
- **THEN** HexIDE binds loopback before launching and passes its allocated port to the child
- **AND** receives the child's connection and exchanges framed language-server messages

#### Scenario: A listener off this machine is refused

- **GIVEN** a TCP listen entry whose endpoint is `tcp://0.0.0.0:6005` or another non-loopback address
- **WHEN** the configuration loads
- **THEN** the entry is refused with a problem naming `localhost`, `127.0.0.1` and `[::1]`, and nothing is bound

### Requirement: A new command or address from the configuration file is announced

`lsp-servers.json` is a file any process running as the user may write, so an entry's first launch or dial SHALL
NOT be silent. The IDE SHALL keep, per entry id, the identity it last reached: the command it starts and, for
a tcp or WebSocket `connect` entry, the address it dials. A new or changed identity SHALL be reported as an
`UnseenCommand` problem and recorded, and the entry SHALL still load. A trial launch from the Language
Servers window SHALL confirm an unseen identity first (#5465).

#### Scenario: An entry that only connects is announced

- **GIVEN** an entry with `transport` `tcp`, no `command`, and endpoint `tcp://192.168.0.100:47321`
- **WHEN** the configuration loads for the first time
- **THEN** a problem says the entry will connect to an address the IDE has not connected to before, naming it
- **AND** the next load reports nothing, until the endpoint changes

#### Scenario: Saving in the window records what the entry reaches

- **GIVEN** an entry saved in the Language Servers window, whose endpoint the IDE dials
- **WHEN** the configuration next loads
- **THEN** it is not announced, because the save recorded its command and address as seen

#### Scenario: A command already seen stays seen

- **GIVEN** a stdio entry whose command line was recorded before addresses counted
- **WHEN** the configuration loads
- **THEN** it is not announced again, because an entry that only launches keeps the identity it had

### Requirement: A declared typing trigger owns the editor gesture

The code editor SHALL invoke on-type formatting after typing a declared trigger and flushing didChange.
For a declared newline, Enter SHALL immediately insert a line break with the current line's indentation
and SHALL skip local block closing and keyword case correction. Without a newline claimant, local Enter
behavior SHALL remain unchanged. Other claimed typing characters SHALL use the same ownership rule.
Replies SHALL be discarded after a document version or identity change or view detachment. Accepted edits
SHALL use the guarded formatting writer and undo together with the typed character or line break,
without holding an undo group open across the request (#2672). For an edit reaching the caret, the caret
SHALL stop before the replacement's (n+1)th line break, or at its end if fewer exist, where n counts line
breaks in the old text from the edit start to the caret. Once stopped at a line break, later insertions
at that position SHALL NOT move it. This mapping SHALL also apply to reduced replies protecting read-only
text. Same-position insertions SHALL retain their array order for on-type and document formatting.
On newline timeout or failure, the editor SHALL apply local Enter indentation without a closer or keyword
correction, subject to the same guards and continued undo group as server edits. A successful empty or
null server answer SHALL leave the initial indentation unchanged. Other triggers SHALL have no fallback.

#### Scenario: A server closes the block

- **WHEN** Enter follows a block opener and the document's server declares newline
- **THEN** the server receives the synchronized text and post-newline position
- **AND** only the server's closer is inserted, with the caret mapped through its indentation edits
- **AND** one undo restores the text before Enter

#### Scenario: One edit inserts the body and closer at EOF

- **WHEN** the opener is the last line and a reply inserts indentation and a closer at the caret
- **THEN** the caret stops before the first inserted line break, after the body indentation
- **AND** the same rule holds when protected edits are dropped from the reply

#### Scenario: A reply outlives its typing version

- **WHEN** typing or undo changes the document before the formatting reply arrives
- **THEN** the reply changes nothing, even if the text was restored to the requested text

#### Scenario: A newline formatter times out

- **WHEN** the newline formatter exceeds its 250 ms budget
- **THEN** cancellation is sent and local Enter indentation is applied if the formatting guards still hold
- **AND** no local closer or keyword correction runs as a fallback
- **AND** one undo restores the text before Enter


### Requirement: Workspace analysis refresh invalidates attached documents

The client SHALL declare `workspace.inlayHint.refreshSupport: true` and
`workspace.semanticTokens.refreshSupport: true` and answer both workspace refresh requests with null.
The registry SHALL preserve the issuing connection. Open code windows and carried-file editors attached
to that connection SHALL re-request hints and full semantic tokens. Code windows SHALL invalidate their
cached analysis and replace the displayed hints and tokens. Refreshes SHALL coalesce per document while
a refresh is pending; closing an editor SHALL remove its subscriptions (#4254).

#### Scenario: A module changes another module's argument hints

- **WHEN** a server requests inlay-hint refresh after a declaration changes
- **THEN** each open document attached to it requests hints again without requiring an edit
- **AND** a code window displays the updated labels
- **AND** a document attached only to another server sends no request

#### Scenario: Semantic refresh arrives in a burst

- **WHEN** a server sends several semantic-token refresh requests while a document's refresh is pending
- **THEN** each request receives null
- **AND** that document sends one full semantic-token request for the burst

### Requirement: Workspace diagnostic pull

The client SHALL request `workspace/diagnostic` only when the provider declares `workspaceDiagnostics`,
after initialization, each diagnostic refresh, and coalesced document closes. Each request SHALL carry
the provider identifier and held result IDs, use the normal request timeout, omit partial-result tokens,
and cancel its predecessor on the connection.

#### Scenario: Closed module findings
- **WHEN** a workspace response contains a full report for a closed URI
- **THEN** its diagnostics and result ID replace that server's findings for the URI in the shared store
- **AND** unchanged reports retain findings, while URIs omitted from the answer are cleared
- **AND** reports for open documents do not replace their per-document pulls

#### Scenario: Closing an editor
- **WHEN** a document closes on a connection offering workspace diagnostics
- **THEN** its last findings remain until a workspace answer replaces them
- **AND** a connection without that capability retains its existing close-clearing behaviour
### Requirement: Claimed commands can request shared code-window actions

The host SHALL expose StartRenameAsync, ShowReferencesAsync and GoToLocationAsync only within a running claimed handler
on that connection, marshalled to the UI thread through core's shared actions. Outside that window all three
SHALL throw InvalidOperationException and show nothing. Vendor commands SHALL route through their
offering connection; editor.action.rename and editor.action.showReferences SHALL remain core's.

#### Scenario: An add-in handles its own command
- **GIVEN** a server's add-in claims a command under its registered `<prefix>.*` namespace
- **WHEN** the user runs that server's action or lens carrying the command
- **THEN** the command routes through that connection to its claimed handler, unless the server declares the command
- **AND** core does not handle the vendor command

#### Scenario: A handler requests a rename in another document
- **WHEN** a running claimed handler calls StartRenameAsync with an available document and valid position
- **THEN** the document opens, the position is checked, the caret navigates, and the existing rename prompt or refusal is shown
- **AND** the host returns true

#### Scenario: A rename target is unavailable
- **WHEN** a running claimed handler calls StartRenameAsync with an unavailable document or out-of-range position
- **THEN** the host returns false without a rename prompt

#### Scenario: A handler supplies reference locations
- **WHEN** a running claimed handler calls ShowReferencesAsync
- **THEN** the supplied locations populate Find References

#### Scenario: A claimed lens navigates to a range
- **WHEN** a running claimed handler calls GoToLocationAsync with an available document and valid zero-based LSP range
- **THEN** the host SHALL open or activate that document's code window and select the range from start to end
- **AND** it SHALL return true

#### Scenario: A navigation target is unavailable
- **WHEN** a running claimed handler calls GoToLocationAsync with an unavailable document, an endpoint outside the text, or a reversed range
- **THEN** the host SHALL return false without changing the selection

#### Scenario: A host call outlives its authorization
- **WHEN** the add-in calls any action without a running claimed handler on its connection
- **THEN** InvalidOperationException is thrown and no UI is shown


### Requirement: Test a configured language server from its definition row

The Language Servers window SHALL offer a user-requested Test action for each bundled or user definition,
resolve its entry once, and pass that same entry to the gated isolated language-server trial. It SHALL
allow only one trial per row at a time, show Testing while running, and retain an accessible text result
beneath the row. The trial SHALL use the editor store's seen-command store and SHALL never register a client
for documents, allow editor callbacks, or generate a declared workspace file.

#### Scenario: Successful test
- **WHEN** a user tests an entry and it initializes
- **THEN** the result shows its reported name and version, or their absence, sorted advertised capabilities,
  any declined capabilities, and the stop outcome
- **AND** disabled entries are tested with a notice explaining normal starts remain disabled
- **AND** Show messages opens the separate `test:<id>` protocol capture

#### Scenario: Silent server
- **WHEN** a test connects but the server never answers initialize within the client's timeout
- **THEN** the result explicitly says so, shows the startup steps and stopping detail, and reports the stop

#### Scenario: Start failure
- **WHEN** the configured command cannot start
- **THEN** the result identifies Connecting and its detail using the live connection step renderer
- **AND** a failed trial declaring a workspace file explains that only a real start generates it with consent

#### Scenario: Declined command
- **WHEN** an unseen or changed command is tested
- **THEN** a confirmation dialog shows the server name and id and the full unchanged command in selectable,
  read-only wrapping monospaced text
- **AND** only Run agrees; Cancel is the default and Escape action, and closing or failing to show declines
- **AND** declining launches nothing and the result says nothing was run, with no Show messages action, since nothing connected
