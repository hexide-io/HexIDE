# addin-system Specification

## Purpose
Define how third-party code extends the IDE: what an add-in is, what the IDE offers it, and what happens
when one misbehaves.

VB6 had a community-extensible IDE, and the tooling built on that surface is part of why people stayed with
it. Reproducing the original mechanism is not possible — it was built on a component technology that does
not exist on the platforms HexIDE targets — so this is a deliberate replacement rather than a port: the same
idea of a community-extensible IDE, expressed in terms the host platform can actually honour.

The trust decisions that gate loading — signing, consent, revocation — are a separate capability
(`addin-trust`). This one covers what an add-in can do once it is allowed to run.

## Requirements

### Requirement: The add-in SDK SHALL have a reviewed public API baseline
The build SHALL check public symbols under `HexIDE.Core/Addins/` and every Core type its public signatures reach
transitively, including record constructors and `Deconstruct`, with PublicApiAnalyzers. Additions SHALL go
in `PublicAPI.Unshipped.txt`; changes and removals SHALL fail until reviewed. A reflection test SHALL enforce
each reached Core type's API entry and source-file RS0016 `error` coverage, and reject non-BCL dependencies
outside Core. Unrelated Core files SHALL remain unguarded. Covering a type SHALL NOT settle whether it stays
SDK surface: the project and component models are covered because SDK signatures reach them today.

#### Scenario: Changing a positional record signature
- **WHEN** a positional parameter is added to or reordered in `AddinEditResult`
- **THEN** the build fails with API diagnostics for its constructor and `Deconstruct`

#### Scenario: Adding a public SDK member
- **WHEN** a public SDK member is added without an API entry
- **THEN** the build fails with RS0016
- **AND** recording the addition in `PublicAPI.Unshipped.txt` permits the build

#### Scenario: Adding a public Core member outside the SDK
- **WHEN** a public member is added in a Core file outside the SDK and its reachable contracts
- **THEN** the API guard does not require a baseline entry for that member

#### Scenario: Reaching a new contract type
- **WHEN** an SDK signature starts reaching another Core type, directly or through another type's signatures
- **AND** that type lacks either its API type entry or an RS0016 `error` section for a declaring source file
- **THEN** the reachability test fails, naming the missing type or unguarded file and the path that reaches it

#### Scenario: Changing a reachable contract
- **WHEN** a public member is added to `FormDefinition` without an API entry
- **THEN** the build fails with RS0016 even though its source is outside `Addins/`

### Requirement: Component classes SHALL describe their designer role and containment
`IComponentClass` SHALL expose default members `ComponentRole Role => ComponentRole.Control` and
`bool IsContainer => false`, so existing implementations retain control semantics without recompilation.
`ComponentRole` SHALL define `Control`, `Form`, `Menu` and `Line`. The designer SHALL use this metadata
for root, menu, line and container recognition rather than testing the Basic provider's concrete classes.
The provider SHALL mark Form, Frame, PictureBox, UserControl and SSTab as containers. A menu's
`Shortcut` and `NegotiatePosition` SHALL be resolved through its class's `PropertiesByName`, and the
menu tree's `SubItems` through Core's property registry. Every class's `PropertiesByName` SHALL hold
exactly its `Properties`, so the form reader and the automation tools never take `SubItems` for a
property.

#### Scenario: A component class describes a designer root
- **WHEN** a component class reports `Role` as `Form`
- **THEN** the designer recognises its instance as the root and uses its `DesignerDoubleClickEvent`

#### Scenario: A component class describes a container
- **WHEN** a class reports `IsContainer` as true and a control is dropped inside its instance
- **THEN** the designer attaches the dropped control to that instance

### Requirement: Add-ins SHALL extend the IDE through a curated host surface
An add-in SHALL receive a single host object at initialization and SHALL reach every IDE capability through
it, and the IDE SHALL NOT require an add-in to reference its internal assemblies.

The surface is deliberately narrow rather than complete. A facade can be kept stable across releases and
reasoned about; direct access to internals would make every refactor a breaking change for the ecosystem
and would leave add-in authors depending on things that were never meant to be contracts.

#### Scenario: Initializing an add-in
- **WHEN** an add-in is loaded
- **THEN** it is given the host object once
- **AND** everything it can do is reachable from that object

#### Scenario: Reaching a capability the host does not expose
- **WHEN** an add-in needs a capability the host surface does not offer
- **THEN** the capability is added to the host surface rather than the add-in reaching past it

### Requirement: Add-ins SHALL be able to report a failure after loading
`IHexIdeHost` SHALL expose `void ReportFailure(string message, Exception? exception = null)` with an
empty default body. HexIDE SHALL log reports at Warning and retain only the latest report per add-in
in memory without changing its status. Options → Add-ins SHALL show the report below the status with
a localized label. See [the host API guide](../../../docs/addins.md).

#### Scenario: Identifying the reporting add-in
- **WHEN** an add-in reports through its owned host
- **THEN** the report belongs to that host's add-in
- **AND** a call through an unowned host uses the calling assembly's origin
- **AND** existing external host implementations need not implement the new member

#### Scenario: Reporting and replacing a failure
- **WHEN** a loaded add-in reports a failure through its host and later reports another
- **THEN** both complete reports are logged at Warning under that add-in's title and id
- **AND** the supplied exception is included in the log
- **AND** only the latest message, report time, and optional exception type and message are retained
- **AND** the add-in's status is unchanged

#### Scenario: Opening the add-in's Options page
- **WHEN** the user opens the page after a report
- **THEN** the page reads its message and local time once, showing them below the status with a localized surrounding label
- **AND** a message longer than 500 characters displays its first 500 plus an ellipsis while the log keeps it whole
- **AND** a page for an add-in without a report shows no report text

#### Scenario: Enablement changes and a new start
- **WHEN** an add-in with a report is disabled and enabled
- **THEN** its existing report is preserved
- **AND** the next IDE start has no report, because reports are not persisted

#### Scenario: A report from an unknown or removed add-in
- **WHEN** an unknown, disabled, consent-withdrawn or disposed add-in reports a failure
- **THEN** the report is logged and otherwise ignored without throwing

### Requirement: Contributions SHALL be removable by the contributor
Registering a menu item, tool window, command, control, project template, debug launch or project type
(`contributed-projects`) SHALL return a handle that removes the contribution when disposed.

Add-ins are loaded and unloaded, enabled and disabled, and may contribute conditionally. Without a removal
handle the only way to withdraw a contribution is to restart the IDE, and every contribution point would
need its own bespoke unregister call.

#### Scenario: Withdrawing a contribution
- **WHEN** an add-in disposes the handle returned by a registration
- **THEN** the contributed item disappears from the surface it was added to

#### Scenario: Withdrawing a control or project template
- **WHEN** an add-in disposes a `RegisterComponent` or `RegisterProjectTemplate` handle
- **THEN** that registration is removed from the toolbox or the templates offered by subsequently opened New Project dialogs
- **AND** disposing the handle again, including during initialization rollback, has no further effect

#### Scenario: Shutting down
- **WHEN** the IDE shuts down
- **THEN** every loaded add-in is disposed

### Requirement: The IDE SHALL offer menu, tool window, command, control and template contribution
The host surface SHALL let an add-in add menu items under Tools or AddIns (case-insensitive), register a dockable tool window
from a factory, register a named command, register a custom VB6 control and put it in the toolbox, and register a
project template. Tool-window ids SHALL be scoped to the owning add-in id: duplicates within an add-in
SHALL be refused before invoking the content factory; different add-ins MAY reuse the same window id.
The owner SHALL remain attached to the host facade after initialization. A control contributed by an owner without the
grant for it SHALL NOT be a container, and a form nesting a control under a class HexIDE didn't build SHALL be held
read-only rather than saved.

These are the extension points the original add-in ecosystem actually used. Controls and project templates
matter disproportionately: a custom control that appears in the toolbox and a project type that appears in
the New Project dialog are what make an add-in feel like part of the product rather than a bolted-on panel.

The container exclusion is not a policy about add-ins; it is a statement of what the IDE can actually do.
Holding controls means drawing them inside the container's own client area, positioning them against its
origin and clipping them to it — none of which the IDE can do inside a control whose drawing it does not
own. Treating a contributed class as a container would therefore produce a file the IDE cannot reproduce
while reporting that it can, which is the one outcome the refusal gate exists to prevent. Refusing to save
such a form is recoverable; writing it is not.

#### Scenario: Contributing a menu item
- **WHEN** an add-in adds a menu item at a named parent location
- **THEN** it appears there, visually separated from the IDE's own items
- **AND** it can supply a predicate that greys the item out when unavailable

Unknown menu locations SHALL be logged with the contributing add-in's identity and requested path, and
the placement SHALL be dropped without removing a separately registered command. AddIns SHALL also accept
a submenu name after `/`; Tools SHALL retain its flat placement. A dropped placement SHALL return a
harmless disposable handle.

#### Scenario: Contributing to an unknown menu location
- **WHEN** an add-in requests a menu location other than Tools or AddIns, including an empty path
- **THEN** the host logs the add-in and requested path and adds no menu item
- **AND** a separately registered command remains available

#### Scenario: Contributing a tool window
- **WHEN** an add-in registers a tool window with a factory
- **THEN** the window docks, floats and hides like a built-in one
- **AND** its content is constructed eagerly at registration

#### Scenario: A tool window for the documents
- **WHEN** an add-in registers a tool window with `ToolWindowPlace.Documents`
- **THEN** it opens as a tab in the document area in use, behind the tab in front if there is one, and the keyboard stays where it is
- **AND** `Show` brings it to the front and gives it the keyboard
- **AND** it stays open when a project is closed, and closing all tabs closes it, as with the Object Browser's tab

#### Scenario: A place that the IDE doesn't know
- **WHEN** an add-in registers a tool window with a `ToolWindowPlace` number that the IDE has no name for
- **THEN** it opens at the right, as one that asks for no place

#### Scenario: Contributing a control
- **WHEN** an add-in registers a custom VB6 control and a toolbox item for it
- **THEN** the control appears in the toolbox and can be placed on a form

#### Scenario: A control with no toolbox item
- **WHEN** an add-in registers a custom VB6 control and no toolbox item for it
- **THEN** the toolbox doesn't offer it

#### Scenario: A control nested under a contributed class
- **WHEN** a form nests a control under a class an add-in contributed
- **THEN** the form opens read-only and the save is refused, with the reason given

### Requirement: Add-ins SHALL be able to contribute a language server
The host surface SHALL let an add-in contribute a language server registration, with a gate that runs before the
server launches and a message channel of the add-in's own on the server's connection, as `lsp-client` specifies. The
registration SHALL return a handle that stops the server and removes it when disposed, and SHALL be accepted after
start-up, since an add-in whose first run waits for consent initialises after the window opens.

A server registered by an add-in SHALL exclusively claim matching documents of projects opened by that same
add-in's project type, as the project-owner routing requirement in `lsp-client` specifies.

An add-in exists to make a server one thing to install rather than an entry to write by hand (#457), and it cannot
do that if the server it brings has to be written into the user's configuration behind their back. The capability
design maps this member to `languageServer.contribute`; the member checks no declaration today, since that design's
host checks are not built.

#### Scenario: Contributing a server
- **WHEN** an add-in registers a language server
- **THEN** the server is launched, routed to and listed as a configured server is, under the add-in's name

#### Scenario: A failed initialisation rolls the server back
- **WHEN** an add-in's initialisation fails after it registered a language server
- **THEN** the server is taken out with its other contributions

#### Scenario: Trust changes during a session
- **WHEN** an add-in is disabled or its consent is revoked
- **THEN** its contributed language servers SHALL be unregistered immediately
- **AND** a launch SHALL check the add-in is still enabled, consented and not revoked, before and after its own gate
- **AND** a refused launch SHALL name the contributing add-in in the connection attempt

### Requirement: Add-ins SHALL be able to observe IDE lifecycle events
The host surface SHALL raise events for project load and unload, file open and close, and run start and
stop, delivered on the UI thread.

An add-in that reacts to what the developer is doing needs to know when it happens; polling is the only
alternative and it is worse in every dimension. Delivering on the UI thread means handlers can touch their
own UI without marshalling, which is what add-in authors will do whether or not it is safe.

#### Scenario: Reacting to a project opening
- **WHEN** a project is loaded
- **THEN** subscribed add-ins are notified on the UI thread with the project's identity

### Requirement: Add-ins SHALL be able to inspect and modify editor and project state
The host surface SHALL expose the active document, the current selection, the project's file list, and
current diagnostics, and SHALL allow navigation and content modification. Positions SHALL be expressed with
the first line and column numbered one. Operations that modify content SHALL be awaitable.

The numbering is not arbitrary: VB6 counts lines from one everywhere it shows them, and an add-in surface
that counted from zero would produce off-by-one bugs in every add-in that displayed a position to a
developer. Awaitable writes matter for automation — a caller that modifies a document and then reads it
back must be able to wait for the edit to land rather than guess.

#### Scenario: Reading the active document
- **WHEN** an add-in asks for the active document
- **THEN** it receives the file's name, path, content and kind, or nothing when no document is active

#### Scenario: Modifying a document and continuing
- **WHEN** an add-in changes a document's content
- **THEN** it can await completion before performing the next operation

#### Scenario: Reading diagnostics
- **WHEN** an add-in asks for diagnostics
- **THEN** it receives them for the whole project or for one file, with severity and position

### Requirement: A failing add-in SHALL NOT affect the IDE or other add-ins
Loading and initializing each add-in SHALL be isolated so that a failure is recorded against that add-in
alone, and the IDE and every other add-in SHALL continue to load. If initialization fails, the IDE SHALL
remove registrations and lifecycle subscriptions made during that initialization, dispose the failed
instance, and retain the original failure even if cleanup throws.

Third-party code fails, and it fails at startup where the damage is greatest. If one add-in throwing
prevented the IDE from starting, the user's only recovery would be to find and delete files by hand — from
an IDE they cannot open.

The same SHALL hold after loading. What an add-in's command, menu item, "can this run now?" check, event handler, project
template or tool-window width throws, when the IDE calls it, SHALL be caught around that call, logged, and reported on the
add-in's Options page by the name the user knows it by, as `ReportFailure` does. A handler that is `async` SHALL be covered
after its first `await` too. The IDE SHALL then carry on. A catch on the UI thread as a whole is not enough: on macOS a menu
item is a native one, whose exception never reaches it (#7890).

#### Scenario: An add-in throws during initialization
- **WHEN** an add-in throws while initializing
- **THEN** it is recorded as failed with the reason
- **AND** its earlier contributions and lifecycle subscriptions are removed
- **AND** the IDE and the remaining add-ins load normally

#### Scenario: A menu item or command throws
- **WHEN** the user runs an add-in's menu item or command and it throws, at once or after an `await`
- **THEN** the IDE carries on with the user's work intact
- **AND** the add-in's Options page says which item failed, when, and with what message

#### Scenario: A check of whether an item can run throws
- **WHEN** an add-in's "can this run now?" check throws while its menu shows
- **THEN** the item is unavailable, and its menu still opens
- **AND** the failure is reported once, until the check next answers

#### Scenario: An event handler throws
- **WHEN** one add-in's event handler throws as a project opens or closes, or as a program starts or ends
- **THEN** the project or program is unaffected, and every other add-in still hears the event

#### Scenario: A project template throws
- **WHEN** an add-in's project template throws when asked its name or whether it is supported
- **THEN** the New Project dialog still opens and works, with the template listed under the add-in's title
- **AND** one that throws while making its project makes none, and is reported

#### Scenario: A tool-window factory throws during initialization
- **WHEN** an add-in registers contributions and then a tool-window factory throws
- **THEN** the factory failure is recorded against the add-in
- **AND** no contribution from that initialization remains
- **AND** cleanup continues even when a removal observer or the failed instance's disposal throws

### Requirement: Each add-in SHALL load in its own isolated context
Each add-in SHALL be loaded into its own unloadable context, and its private dependencies SHALL resolve
only from the files its package declares. Types the host shares with add-ins SHALL resolve from the host so
that a shared type has one identity.

Two add-ins shipping different versions of the same library must not fight, which is what a single shared
load context guarantees. Resolving dependencies only from declared files closes a real hole — otherwise a
dependency could be introduced by dropping a file into the folder, bypassing whatever verified the package.
Making contexts unloadable is what a future live-unload capability would need.

#### Scenario: Two add-ins depending on different versions of one library
- **WHEN** two add-ins each ship a different version of the same dependency
- **THEN** each resolves its own version

#### Scenario: An undeclared assembly in the package folder
- **WHEN** an assembly that the package does not declare is present in the add-in's folder
- **THEN** it is never loaded from that folder

### Requirement: An add-in SHALL load only files inside its own folder
The entry and every assembly a package lists SHALL be a relative path that stays inside the package's folder, reached through
no link below that folder, and SHALL name no device or file stream. A package naming any other SHALL NOT load, SHALL be
refused before its entry is opened or consent is asked, and SHALL be listed with an error naming the file. This SHALL hold
for an unsigned package in developer mode too, and SHALL be checked again when the package loads (#6416). The package's own
folder MAY be a link, but not to another computer.

On Windows a package whose own folder is a link to another computer, a network drive's included, or a link that can't be
followed, SHALL be refused at each start and when the package loads, with nothing asked of the place it leads to. Its row SHALL
name that place (#7882). One that leads to the share the add-ins folder is itself on SHALL be followed.

A package holding a link anywhere below its folder SHALL be refused before any of its files is read, its manifest included,
and without following the link, each time the package is verified (#7804). Its row SHALL name the link.

#### Scenario: An unsigned entry above the package
- **GIVEN** developer mode with unsigned add-ins allowed
- **WHEN** a package's manifest names its entry `../Other.dll`
- **THEN** nothing is loaded, consent isn't asked, and its row names `../Other.dll`

#### Scenario: A folder that becomes a link while consent is asked
- **WHEN** a folder on the way to the entry becomes a link after discovery, and the user then allows the add-in
- **THEN** it doesn't load, and its row names the folder

#### Scenario: A package folder that is a link to another computer
- **WHEN** HexIDE starts on Windows with a folder in `addins` that is a link to `\\server\share\probe`
- **THEN** that computer isn't contacted, the package isn't loaded, and its row names `\\server\share\probe`

#### Scenario: A package folder that is a link to a build's output
- **WHEN** a folder in `addins` is a link to a folder on this computer
- **THEN** the package is verified and loaded as any other

#### Scenario: A signature file that is a link to another computer
- **WHEN** HexIDE starts with a package whose `addin.sig` is a link to a file on another computer
- **THEN** that computer isn't contacted, and the package's row names `addin.sig`

### Requirement: An add-in that couldn't be checked SHALL be listed with the reason
When something fails while HexIDE checks a package, before it loads or as it loads, the package SHALL NOT load, and SHALL be
listed with an error that gives the reason (#7904). The failure SHALL cost only the packages checked while it lasts: a file of
HexIDE's own that couldn't be read SHALL be read again for the next one. An add-in HexIDE ships SHALL NOT depend on that
reading. A manifest that doesn't list its files, each with a path and a hash, SHALL be refused in the same way, for an unsigned
package in developer mode too.

#### Scenario: One of HexIDE's own files is locked at start
- **GIVEN** two allowed add-ins from other publishers, and a file beside HexIDE that can't be read while the first is checked
- **WHEN** HexIDE starts
- **THEN** the first doesn't load, and its row in Options says it couldn't be checked and why
- **AND** the second loads

#### Scenario: An unsigned manifest whose files are null
- **GIVEN** developer mode with unsigned add-ins allowed
- **WHEN** a package's manifest says `"files": null`
- **THEN** nothing is loaded, consent isn't asked, and its row says why

### Requirement: Add-ins SHALL be independently enabled and disabled
The IDE SHALL let a user disable an add-in without removing it, SHALL persist that choice, and SHALL skip
disabled add-ins at load. Enablement SHALL be independent of whether the user has consented to the add-in. Disabling
an add-in, or revoking its consent, SHALL take out at once every menu item, command, tool window, Options page, project
template and language server it registered, whenever it registered them, and SHALL take out at once any it registers
afterwards. While it is disabled or without consent, none of its event handlers SHALL run. Its code SHALL stay loaded until
restart.

These are different questions — "do I trust this?" and "do I want it running right now?" — and collapsing
them makes both worse. A user disabling an add-in to isolate a problem should not have to re-make a trust
decision to turn it back on.

#### Scenario: Disabling an add-in
- **WHEN** a user disables an add-in
- **THEN** it does not load on the next start, and the choice survives restart

#### Scenario: Re-enabling a previously consented add-in
- **WHEN** a user re-enables an add-in they had already allowed
- **THEN** it loads without asking for consent again

#### Scenario: Disabling an add-in during a session
- **WHEN** a user disables a loaded add-in that opened a tool window after it started
- **THEN** the tool window, and its menus, commands and Options page, are taken out at once

#### Scenario: A project opened after an add-in is disabled
- **WHEN** a user disables a loaded add-in, or withdraws its consent, and then opens a project
- **THEN** the add-in isn't told of the project
- **AND** if the user enables it again in the same session, it is told of the next one

### Requirement: An add-in SHALL see a document's whole file, and SHALL NOT change its header
The content an add-in reads for a form, module or class SHALL be the whole file as the code window holds it,
header included, and every position it reads or writes SHALL be counted from the top of the file. Replacing a
document's content SHALL accept either the whole file with its header unchanged or the code alone, keeping the
header, and SHALL be refused if it would change the header, or a member's attribute lines other than by moving or
renaming them with that member or deleting them with its declaration. An edit to a range of a document SHALL be
refused if its requested span would change the header or any other read-only region. An empty range edit
removing a declaration's whole text SHALL also remove its Attribute run, as a key deletion does. Either refusal SHALL tell the add-in why, and
a refusal for a member's attribute lines SHALL name the member.

An add-in SHALL be able to name a document by its project as well as its name, and SHALL be able to reach a
document of any loaded project rather than the startup project alone. Where an add-in names a document that
more than one loaded project has, and does not say which, the call SHALL be refused rather than answered from
whichever project was loaded first.

An add-in and the developer must agree on what a line number means; the code window numbers from the top of
the file, so the add-in surface does too. Refusing rather than silently keeping the old header matters for the
same reason every write is awaitable: a caller that writes and reads back has to be able to tell that its
write did not land.

#### Scenario: Reading a form
- **WHEN** an add-in reads a form that is open
- **THEN** it receives the form's designer block and code together, as the file holds them

#### Scenario: Reading a document by name
- **WHEN** an add-in calls `TryGetDocument` with a document name and optional project
- **THEN** HexIDE SHALL return its open buffer or, when closed, its whole-file model text
- **AND** SHALL NOT open a code window, activate a tab or move the caret
- **AND** a name that resolves to no document or more than one SHALL return a reason instead of content
- **AND** an older host using the default interface member SHALL refuse with a reason without navigating

#### Scenario: Rewriting a module and keeping its header
- **WHEN** an add-in replaces a module's content with text whose header is unchanged
- **THEN** the replacement is applied

#### Scenario: Applying a block of code alone
- **WHEN** an add-in replaces a document's content with code that has no header
- **THEN** the code is applied and the document keeps its header

#### Scenario: Two projects with a document of the same name
- **WHEN** an add-in names such a document without naming a project
- **THEN** the call is refused and the add-in is told the name is ambiguous

### Requirement: Add-in tool window placement SHALL survive delayed registration
The IDE SHALL save contributed tool windows by their registration ID in a separate add-in key namespace,
including their open state, left/right/bottom dock region, stack order and proportion. It SHALL retain saved entries
before the matching add-in registers, including across eager saves, and apply them when registration arrives.
Reset Window Layout SHALL discard saved add-in placements, return open registered add-in tools to the right
column, or among the documents if they were registered for that, and keep closed tools closed. A new tool SHALL use the right column
by default. A saved place SHALL win over the place that the add-in asks for, except one at the right that was saved
before the add-in asked for the documents: such a window SHALL move there once, when it's next placed, in named layouts too
([#8918](https://github.com/hexide-io/HexIDE/issues/8918)). A window that its add-in took back SHALL NOT be offered among the closed tabs or placed by a layout.

#### Scenario: An add-in registers after the layout is loaded
- **WHEN** a saved add-in tool registers after startup
- **THEN** an open tool returns to its saved region, order and proportion
- **AND** a saved closed tool remains closed until explicitly shown

#### Scenario: Saving before registration
- **WHEN** the IDE saves its layout before a saved add-in tool registers
- **THEN** its saved entry is preserved for later registration

#### Scenario: An add-in starts to ask for the documents
- **WHEN** the saved layout has an add-in's window at the right, and a newer version of the add-in registers it with `ToolWindowPlace.Documents`
- **THEN** the window opens among the documents, and the layout records that it was asked for
- **AND** if the developer moves it back to the right, it's there at the next start
- **AND** a window saved closed stays closed, and moves when it's shown

#### Scenario: A window among the documents after a restart
- **WHEN** HexIDE starts again and the add-in registers its window
- **THEN** the tab has its place among the other tool tabs, and is in front only if it was in front, or if no other tab is open
- **AND** a window that the developer docked elsewhere is there, beside the code too
- **AND** one that floated is where it was docked before it floated, since it registers after the floating windows are restored
  ([#9216](https://github.com/hexide-io/HexIDE/issues/9216))

#### Scenario: A window for each open file
- **WHEN** an add-in takes back a window among the documents, since its file was closed
- **THEN** the saved layout has no entry for it
- **AND** if a file was open when HexIDE closed, the status bar doesn't name its window as unavailable at the next start

#### Scenario: A window taken back and registered again
- **WHEN** an add-in takes back a window among the documents and registers it again in the same session
- **THEN** it's back in the place it had, wherever the developer had put it, and among the documents behind the tab in front
- **AND** the pane with the keyboard keeps it, and the document in use stays that, both when the window goes and when it comes back
- **AND** if the window that goes had the keyboard, the tab in front gets it

#### Scenario: Resetting with registered add-in tools
- **WHEN** the developer resets the window layout with add-in tools registered
- **THEN** open add-in tools return to the default right column
- **AND** closed add-in tools remain closed

### Requirement: Contributed tools SHALL declare a measured usable width
A contributed tool's content MAY implement `IToolWindowMinimumWidth` to measure the width at which its
controls fit. On first display in a dock, the IDE SHALL grow that dock's column to the measured width,
borrowing only space above the document column's minimum. This SHALL NOT impose a permanent resize
minimum. A saved width and later user resizing SHALL be retained. Tools without a declaration SHALL
keep their existing sizing.

#### Scenario: AI Chat opens in the default left dock
- **WHEN** AI Chat is first displayed in the narrow left dock
- **THEN** the column grows to fit its measured prompt, Send and New row, subject to the document minimum
- **AND** the Toolbox alone retains its narrow default

#### Scenario: The developer narrows the dock afterwards
- **WHEN** the developer resizes a dock after its initial usable width has been applied
- **THEN** subsequent layout passes and showing that tool again retain the chosen width

### Requirement: Schema 2 capability declaration validation and packing
Schema 2 and later manifests SHALL contain a top-level `capabilities` array containing only unique,
case-sensitive identifiers from `project.read`, `project.write`, `program.run`, `ui.contribute` and
`languageServer.contribute`. Invalid or missing declarations SHALL be incompatible before trust
verification, including in developer mode. The declaration SHALL be covered by the existing raw-byte
manifest signature and hash. Schema 1 and older manifests SHALL retain compatibility without requiring
this field. Host enforcement is tracked separately in #459's unarchived change.

The packer SHALL emit the current schema (3 since #4109) with an explicit array (empty when none are requested), sort identifiers
ordinally, accept repeated `--capability` arguments, and validate before modifying its output directory.
Bundled add-ins SHALL declare their own current host use.

#### Scenario: Invalid declaration
- **WHEN** a schema 2 or later manifest has no declaration, null, a non-array, a non-string entry, a duplicate or an unknown identifier
- **THEN** verification returns Incompatible before trust checks

#### Scenario: Packing without capabilities
- **WHEN** a publisher packs an add-in without `--capability` arguments
- **THEN** its signed manifest contains the current schema and an empty capabilities array

#### Scenario: Packing an invalid declaration
- **WHEN** a publisher passes an unknown or duplicate capability
- **THEN** packing fails before touching the output directory

### Requirement: Verified declaration metadata preserves build provenance
Successful package verification SHALL produce an immutable declaration snapshot containing the add-in
id, publisher id, manifest hash, legacy state and declared capabilities. Registry metadata SHALL expose
that snapshot before consent. Failed verification SHALL NOT produce a verified declaration snapshot.
Legacy schemas SHALL be identified as lacking a declaration, even if a stray capabilities field exists;
an explicit schema-2 empty list SHALL remain distinguishable from that absence. This metadata SHALL
represent declarations, not capability grants or observed host use.

#### Scenario: Inspecting a build before consent
- **WHEN** a verified schema-2 package awaits consent
- **THEN** registry metadata exposes its declaration and exact manifest hash without executing its code

#### Scenario: Legacy declaration absence
- **WHEN** a schema-0 or schema-1 package verifies successfully
- **THEN** its snapshot identifies legacy absence and contains no declared capabilities

#### Scenario: Verification fails
- **WHEN** a package is untrusted or incompatible
- **THEN** it has no verified declaration snapshot

### Requirement: Add-in chrome titles follow the IDE language without callbacks
Tool window, menu item and command registration SHALL accept `AddinTitle` alongside every existing string
signature. Labels SHALL follow live IDE language changes using only data copied at registration, without
add-in callbacks or dictionary rereads. Plain text and translations SHALL share one display boundary and
retain existing access-key treatment. The title API SHALL expose only inert data.

#### Scenario: Owned IDE key and Pseudo
- **WHEN** first-party `com.hexide.aichat` registers its pane and Tools item with `Str.AIChat.*` keys
- **THEN** their text comes from the active pack, changes on a language switch, and is bracketed in Pseudo

#### Scenario: Translated package text
- **WHEN** a title contains plain text and translations in the brand `text`/`translations` shape
- **THEN** it resolves through `BrandText.LanguageChain` and `DistributionText.Resolve`: resolved IDE language,
  its neutral, `en`, then the plain text
- **WHEN** a title supplies `fr-CA`, `fr` and `en` translations
- **THEN** `fr-CA` selects the regional text, its absence selects `fr`, then `en`, then the plain text
- **AND** changing the IDE language re-resolves the title

#### Scenario: Registration refuses invalid data before contributing anything
- **WHEN** a key is absent from the canonical pack, outside the add-in's owned area, a translation language
  is malformed, or a translation is empty
- **THEN** registration throws `ArgumentException` identifying the invalid data and contributes nothing
- **AND** no tool content factory runs

#### Scenario: Key ownership is closed by default
- **WHEN** any add-in requests an IDE key
- **THEN** the only allowed area is `Str.AIChat.`, owned by the id `com.hexide.aichat` with either verified
  `IsFirstParty` status or `DeveloperUnsigned` status; every other area, including consent and signing, is refused
- **AND** a signed third-party package claiming that id gains no key access
- **AND** an unsigned AI Chat loaded under `com.hexide.aichat` in Debug developer mode with unsigned loading enabled
  owns that area; an unsigned package with any other id gains no key access

#### Scenario: Two packages declare one id
- **WHEN** multiple package folders declare the same add-in id
- **THEN** the IDE SHALL select one before initializing any of them: a verified package wins over an unsigned
  package regardless of folder order; between packages of the same kind, the first in folder order wins
- **AND** the other packages are never initialized and contribute nothing
- **AND** Options → Add-Ins lists each loser with status `Error` and a message naming the id and winning folder
- **AND** the key-area owner allow-list is pinned by a test, with an owner for every area and no overlapping areas

#### Scenario: Add-in data changes after registration
- **WHEN** an add-in mutates its translations dictionary and the IDE switches languages several times
- **THEN** only the registration-time copy is read, with no subsequent dictionary member access
- **AND** no add-in factory, invocation or predicate delegate runs to obtain text

#### Scenario: The public title API remains inert
- **WHEN** the title type and its registration overloads are inspected
- **THEN** they expose no text callback, event, or add-in-implemented interface for later invocation
- **AND** the translations dictionary is accepted solely for copying during registration

#### Scenario: Existing string calls
- **WHEN** an add-in uses an existing string registration signature
- **THEN** its label remains literal through language switches and its handle removes the contribution as before

#### Scenario: Other titles and menu paths
- **WHEN** an add-in contributes a debug launch, project type, or menu parent path such as `Tools` or `AddIns/name`
- **THEN** these retain their existing plain titles or path identifiers without translation

### Requirement: Add-in chrome text is validated before registration
Tool-window titles, menu-item labels and command labels SHALL pass one shared check for both string and
`AddinTitle` overloads, including every translation regardless of active language. Text MUST be trimmed,
nonempty and at most 128 UTF-16 code units, without control, Format, LineSeparator or ParagraphSeparator
characters except U+200C/U+200D. Invalid text SHALL throw a descriptive `ArgumentException` before registration
or any content factory runs. Text MUST be valid UTF-16. Refusals SHALL remain English regardless of the IDE
language and identify the broken rule without quoting the text; a translation refusal SHALL name its language.

#### Scenario: Unsafe literal or translation
- **WHEN** any of the three registration calls receives empty, whitespace-only, untrimmed or 129-character
  text, or text containing a tab, U+202E, U+2066, U+200B, U+FEFF, U+2028, U+2029 or supplementary Format character U+E0001
- **THEN** registration refuses it through either overload, including when it occurs only in a translation
- **AND** nothing is registered and no factory runs
- **AND** an uncaught refusal during initialization makes the add-in fail to initialize

#### Scenario: Specific English refusal in a German IDE
- **WHEN** the IDE is in German and a title or translation breaks a text rule
- **THEN** the English exception names empty/whitespace-only text, leading/trailing whitespace, the excessive
  length and limit, or the refused character's code point and zero-based UTF-16 index, as applicable
- **AND** an unpaired high or low surrogate is refused as invalid UTF-16 with its index
- **AND** a translation refusal also identifies its language without quoting the unsafe text

#### Scenario: Ordinary international text and access keys
- **WHEN** text is exactly 128 code units, ordinary Arabic or Hebrew, a Persian word with U+200C,
  an emoji sequence with U+200D, or text containing an access-key underscore
- **THEN** registration accepts it and retains the supplied text

#### Scenario: Owned key has no literal text
- **WHEN** an authorized add-in registers `AddinTitle.FromKey` with a valid owned IDE key
- **THEN** the empty `Text` field does not undergo the display-text check
- **AND** the title resolves from the IDE's packs under the existing key-ownership rules

### Requirement: A packaged add-in SHALL contribute settings to its own Options row
The IDE SHALL associate a page registered through the add-in's host with its package directory and
compare the directory paths case-sensitively. Options → Add-Ins SHALL show the control returned by
the registered factory below that package's details.

#### Scenario: Opening Options after a packaged add-in registers a page
- **WHEN** the user opens Options after an add-in package registers a page through its host
- **THEN** the package's row shows the contributed control

#### Scenario: A refused duplicate has a separate Options row
- **WHEN** a refused duplicate has the same add-in id as a package that contributed an Options page
- **THEN** the contributed control appears only on the winning package's row, even if the folders differ only in case

### Requirement: A person's add-ins SHALL live in a folder that an update leaves alone
The IDE SHALL look for add-ins in two folders: `addins` with the program, where its own are, and `addins` beside the person's
settings, which Options names and makes (#8605). An update replaces the first, on a Mac with the whole application.

Both SHALL get the same checks: the signature, the withdrawn list, links, and the question before a build runs for the first time. A
folder that isn't there or can't be read SHALL NOT cost the add-ins of the other. The person's folder SHALL NOT be read where it is a
link to another computer, or one that can't be followed.

Of two packages with one id, a verified one SHALL win over one that isn't. Of two verified ones by one publisher the newer version SHALL
win, by the version in the signed manifest, except that of HexIDE's own the one with the program SHALL win. A version that can't be read
SHALL count as older. Otherwise the one with the program SHALL win. The other SHALL be listed with the reason, and SHALL NOT come in the
place of one that was blocked or withdrawn. A newer one that this HexIDE is too old for SHALL NOT count, and its row SHALL say what it
needs. Switching off the one that runs SHALL switch off that other as well, since it would come in its place at the next start.

An add-in that is switched off SHALL stay off when it is moved or copied into the person's folder, until the person switches it on
there. "Allowed" goes by the build, and it would otherwise run on an answer from before. Where the one that is off still lies with the
program and the build in the person's folder was never allowed, HexIDE SHALL ask instead: that is a newer build beside an old one that
takes an administrator to delete. Allowed, it SHALL run at every start from then on, for as long as it's there.

#### Scenario: Updating HexIDE on a Mac
- **GIVEN** an add-in in the person's folder that was allowed
- **WHEN** `HexIDE.app` is replaced by a newer one
- **THEN** the add-in loads as before, and nothing is asked

#### Scenario: The same add-in in both folders
- **WHEN** both folders hold a package with the same id and version, signed by one publisher
- **THEN** the one with the program loads, and the other's row says which folder has the id

#### Scenario: A newer version in the person's folder
- **GIVEN** an add-in in the program's folder that was allowed
- **WHEN** its publisher's next version is put into the person's folder, and HexIDE starts
- **THEN** HexIDE asks about the new one, and the old one doesn't run, whatever the answer

#### Scenario: A higher version by somebody else
- **WHEN** the package in the person's folder has the same id and a higher version, and is unsigned or signed by another publisher
- **THEN** the one with the program loads

#### Scenario: An add-in was switched off, and is then moved into the person's folder
- **GIVEN** an add-in in the program's folder that was allowed and then switched off
- **WHEN** it is moved into the person's folder and HexIDE starts
- **THEN** it is listed there as switched off, and doesn't run

#### Scenario: AI Chat is switched off, and an older AI Chat lies in the person's folder
- **WHEN** HexIDE starts
- **THEN** the one with the program doesn't run, and the older one runs only if the person allows it

### Requirement: Package folders SHALL be told apart as the add-ins folder tells them apart
The status and the enabled choice of an add-in SHALL belong to its package folder. Whether two folder names that differ only
in case are one folder SHALL follow how the add-ins folder they lie in treats case, not the operating system (#6094). Finding
that out SHALL write nothing there.

#### Scenario: Turning off a refused duplicate where case is told apart
- **WHEN** `addins/A` is loaded, `addins/a` was refused as its duplicate, and the user turns off the row of `addins/a`
- **THEN** `addins/A` stays loaded, now and at the next start

#### Scenario: A choice saved under another spelling where case is ignored
- **WHEN** an add-in was turned off under another spelling of its folder's name
- **THEN** it stays off

### Requirement: Add-in Options details SHALL follow the active IDE language
The add-in Options page SHALL localize publisher, fallback metadata, toggle, consent, trust reasons
and status text. It SHALL refresh these properties and load messages when the IDE language changes and
unsubscribe when Options closes. Manifest metadata SHALL remain unchanged. Load messages SHALL retain
their key and arguments; `AddinInfo.CompatibilityError` SHALL remain the original load-time string.

#### Scenario: Switching language with an add-in page open
- **WHEN** the developer changes the IDE language while inspecting an add-in
- **THEN** the page's host-owned details and load message use the new language
- **AND** the signed manifest metadata is unchanged

### Requirement: A granted owner SHALL be able to add resources from its own assembly
`IHexIdeHost.RegisterResources` SHALL add an Avalonia resource dictionary named by an `avares://` address in the calling assembly, only for
an owner that HexIDE's own grant table names, and only with keys in the families its grant names. The IDE's own host SHALL refuse the call;
an add-in's owned host SHALL pass its origin and its calling assembly.

#### Scenario: A provider adds its controls' themes
- **WHEN** the Basic provider registers its control themes at startup, through the owned host the IDE composes for it
- **THEN** its controls draw with those themes in the designer and when the program runs
- **AND** `App.axaml` names none of the provider's resources

#### Scenario: An owner with no grant
- **WHEN** an add-in without a grant registers a dictionary
- **THEN** it is refused and nothing is merged

### Requirement: A registered dictionary SHALL NOT change what the IDE shows
Every key, in merged and theme dictionaries too, SHALL be read before anything merges, and one refused key SHALL refuse the whole dictionary.
A key SHALL be refused if it is `Str.*`, is held by the IDE or another owner, is a type outside the grant or the calling assembly, or is
neither a string nor a type. A root that isn't a resource dictionary SHALL be refused. Each refusal SHALL be logged naming the key and both
owners.

#### Scenario: A key another owner holds
- **WHEN** an owner registers a dictionary holding a key the IDE or another owner already holds
- **THEN** the whole dictionary is refused, the log names the key and both owners, and the key keeps its value

#### Scenario: A consent dialog's text
- **WHEN** a dictionary holds a `Str.*` key, at its top or in a merged dictionary, even one its owner's grant would cover
- **THEN** the dictionary is refused and the IDE's text is unchanged

### Requirement: A granted owner SHALL be able to draw the designer's controls, one owner at a time
`IHexIdeHost.RegisterDesignerPictures` SHALL make the caller what draws the form designer's controls, only for an owner whose grant in
HexIDE's own table says so (#5591). The IDE's own host SHALL refuse the call. While one registration holds, another SHALL be refused, and
disposing a registration SHALL take out that registration only.

#### Scenario: The provider draws the designer's controls
- **WHEN** the Basic provider registers its drawer at startup, through the owned host the IDE composes for it
- **THEN** each control the designer shows is the picture that drawer made

#### Scenario: An owner with no grant for it
- **WHEN** an add-in whose grant doesn't name designer pictures, or that holds no grant, registers a drawer
- **THEN** it is refused and nothing draws for it

#### Scenario: A second drawer
- **WHEN** a granted owner registers a drawer while another owner's is held
- **THEN** it is refused, naming both owners, and the first drawer stays

#### Scenario: A drawer withdrawn off the UI thread
- **WHEN** an owner disposes its drawer's registration off the UI thread
- **THEN** disposal returns without waiting for the UI thread and the designer stops asking that drawer (#6051)
- **AND** a granted owner can register a replacement immediately, which the queued withdrawal leaves in place

#### Scenario: The place a drawer is lent
- **WHEN** a drawer asks the designer to hold an object that isn't a control, a control that has a parent, or a second control
- **THEN** it is refused, and the drawer can take out only the control it was lent

### Requirement: Component registration SHALL be owned
`RegisterComponent` and `RegisterToolboxItem` SHALL register under the owner the add-in's own host names, and the IDE's
own host SHALL refuse both (#5594). Without a grant in HexIDE's own table naming components, a class whose role isn't
`Control`, or a container, SHALL be refused. The registry SHALL start empty, and the Basic provider SHALL register its Form,
controls and toolbox items the same way.

#### Scenario: The provider's controls
- **WHEN** the Basic provider registers its Form, its controls and their toolbox items at startup, through the owned host
  the IDE composes for it
- **THEN** the toolbox offers its controls in VB6's order, with their icons, and the designer places them

#### Scenario: An add-in registers a form, menu, line or container
- **WHEN** a signed third-party add-in registers a class whose role is `Form`, `Menu` or `Line`, or that's a container
- **THEN** it is refused, naming the add-in and the class, and the designer offers no such class

#### Scenario: Disabling an add-in that registered a control
- **WHEN** an add-in that registered a control and its toolbox item is disabled, or its consent is revoked
- **THEN** the toolbox drops the item and the designer stops offering the class, and the provider's controls stay (#5601)

### Requirement: A type-name namespace SHALL be kept by the grant that names it
A grant in HexIDE's own table SHALL name the type-name namespaces its owner keeps: `VB`, and its control libraries' names
(#5599). A class whose type name is in a namespace any grant keeps, in any case, SHALL be refused to every other owner,
whether or not the keeper has registered anything yet. A control library SHALL register only under a namespace its owner's
grant keeps, so only the Basic provider registers one today.

#### Scenario: An add-in registers a VB type name first
- **WHEN** a signed third-party add-in registers a plain class named `VB.Gauge` before the provider has registered anything
- **THEN** it is refused, naming the add-in, the class and the namespace's keeper

#### Scenario: An add-in registers a type name in a library's namespace first
- **WHEN** a signed third-party add-in registers a class named `MSComctlLib.Gauge`, before or after the provider registers
  its libraries
- **THEN** it is refused, naming the namespace's keeper

#### Scenario: An add-in registers a control library
- **WHEN** a signed third-party add-in registers a control library
- **THEN** it is refused, and the Components dialog doesn't list it

### Requirement: A component class SHALL be taken at its first answers
HexIDE SHALL read a component class's role, whether it's a container and its type name once, and SHALL use those answers for
the registration's checks and everywhere after (#5748, #5609). A type name SHALL be two names with a dot between, such as
`Acme.Gauge`, each a letter followed by letters, digits and underscores. A class with any other SHALL be refused.

#### Scenario: A plain control later says it's a container
- **WHEN** an add-in without the grant registers a control whose class then answers that it's a container
- **THEN** the designer doesn't offer it as a drop target, and it gets no page call

#### Scenario: A control later gives another type name
- **WHEN** a registered control's class then gives another type name, and a form holding it is saved
- **THEN** the form's file names the type it registered

#### Scenario: A type name with a line break
- **WHEN** an add-in registers a class whose type name holds a space or a line break
- **THEN** the registration is refused, naming the add-in and the name

### Requirement: A control library SHALL be taken at its first answers
HexIDE SHALL read a control library's name, GUID, version, file and description once, as it registers (#7735). It SHALL match
references, name the library's controls and write the project's and the form's `Object` lines from those answers, and never
from a line the library gives.

#### Scenario: A library that later answers differently, or throws
- **WHEN** a registered library changes its answers or throws, and one of its controls is placed or the library is ticked in
  the Components dialog
- **THEN** the form or project gets the line for the library that registered

### Requirement: A control library's identity SHALL be one an Object line can hold
A library SHALL be refused unless its GUID is one in braces, its version is two hexadecimal numbers with a dot between, and
its file is a plain file name of ASCII letters, digits, underscores, hyphens and spaces with an extension (#7735).

#### Scenario: A library whose file names a folder or another computer
- **WHEN** an owner registers a library whose file holds a path or a line break
- **THEN** it is refused, naming the owner and the library, and nothing is looked up at that path

### Requirement: A control library SHALL offer only plain controls its owner may name
A control a library offers SHALL be left out, and the reason logged, unless its role is a plain control's and its type name
is in a namespace its owner's grant keeps (#7735). The library's other controls SHALL still be offered.

#### Scenario: A library offers a control under VB's name
- **WHEN** a library whose owner's grant doesn't keep `VB` offers a control named `VB.CommandButton`
- **THEN** the toolbox doesn't offer it, and offers the library's others

### Requirement: A component class's own words SHALL stay inside their quotes
Where a reply quotes a component class's text, such as its refusal to switch a page, a double quote in the text SHALL become a
single one, a line break a space, and long text SHALL be cut short (#7735).

#### Scenario: A refusal holding a double quote
- **WHEN** a class refuses a page switch with text that holds a double quote
- **THEN** the reply's quotes still hold the whole of the class's text

### Requirement: A component registration SHALL only add
A class whose type name a registration holds, in any case and the owner's own included, SHALL be refused, naming both
owners, and so SHALL a library whose name or GUID a registered library holds (#5594, #5599). A toolbox item SHALL be
refused unless its owner registered the class, and the toolbox SHALL offer a class once at most.

#### Scenario: A held type name
- **WHEN** an add-in registers a class whose type name another registration holds, in any case
- **THEN** it is refused, naming both owners, and the first registration stands

#### Scenario: A toolbox item for a class that isn't the owner's
- **WHEN** an add-in registers a toolbox item for a class another owner registered, or that nobody registered
- **THEN** it is refused and the toolbox is unchanged

#### Scenario: A held library
- **WHEN** an owner registers a library whose name or GUID another registered library holds
- **THEN** it is refused, naming both owners, and the first library stands

### Requirement: A control library SHALL be asked what it offers only when that's needed
A library registered through `RegisterControlLibrary` SHALL be asked what controls it offers only when something first needs
to know, such as the toolbox showing a project that references it, and again only after the libraries change (#5599). A
library that throws when asked SHALL offer nothing, and the others SHALL still offer theirs.

#### Scenario: A project that references no library
- **WHEN** the toolbox shows a project that references no library
- **THEN** no library is asked what it offers

#### Scenario: A library registered after its project is shown
- **WHEN** a library is registered, or taken out, while the toolbox shows a project that references it
- **THEN** the toolbox offers its controls, or stops offering them

#### Scenario: Disabling an add-in that registered a library
- **WHEN** an add-in that registered a control library is disabled, or its consent is revoked
- **THEN** the Components dialog stops listing the library and the toolbox stops offering its controls, and the provider's
  libraries stay (#5601)

### Requirement: Grants SHALL be held only by the owners HexIDE names
A grant for an owner the IDE composes SHALL match only an origin marked as composed, which nothing that reads a package's manifest marks.
Any other grant SHALL match only a package signed by the first-party key. No grant SHALL name a key the trust and consent views read. When
phase 3 of #3411 loads the Basic provider as a bundled add-in, its grant SHALL move to that first-party package with its id, and the
composed origin SHALL go.

#### Scenario: A package named after the provider
- **WHEN** a package whose manifest names it `hexide.basic`, signed or not, registers resources
- **THEN** it holds no grant and is refused

#### Scenario: The trust and consent views
- **WHEN** the grant table is read against the resource keys the trust and consent views read
- **THEN** no grant's families reach any of them

### Requirement: HexIDE's own ids SHALL be kept from other packages
A package whose manifest id is `hexide.` or under it, compared without regard to case, SHALL NOT load unless the
first-party key signed it, and SHALL be listed with an error naming the reserved id (#5597). What an add-in contributed
SHALL be kept by its owner and whether HexIDE composes that owner, so disabling a package, or revoking its consent, SHALL
never take out a composed owner's registrations, whatever id the package's manifest names.

#### Scenario: A third-party package named after the provider
- **WHEN** a signed third-party package's manifest names it `HexIDE.Basic`
- **THEN** it doesn't load, and its row names the reserved id

#### Scenario: Disabling a package with the provider's id
- **WHEN** a package with the provider's id is disabled, or its consent is revoked
- **THEN** the provider's themes, text and drawer stay, including those it registers afterwards
