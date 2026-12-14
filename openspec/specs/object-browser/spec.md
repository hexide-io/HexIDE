# object-browser Specification

## Purpose
Define the Object Browser: a browser over every type and member visible to the project, from the project's
own code to the libraries it references.

In a language with no cross-file navigation and no import statements to read, it is how a developer finds
out what exists. That makes it more central than the equivalent in a modern IDE, where the same questions
are answered by go-to-definition and completion — here it is often the only way to discover a member at all,
which is why VB6 gave it a dedicated key.

## Requirements

### Requirement: Project designer members join code declarations
For a project form or a module with a designer half, the browser SHALL retain its code symbols and add
its named controls once per case-insensitive name, including every menu level, as property members with
`WithEvents <name> As <class>` signatures. It SHALL add the designer root class's currently listed
properties, omit its intrinsic events, and sort the combined list case-insensitively by name without
merging code/property name clashes.

#### Scenario: A form with a button and no code
- **WHEN** the developer selects a project form containing Command1 and no code
- **THEN** its members include `WithEvents Command1 As CommandButton` and root properties such as Caption
- **AND** no intrinsic Load event appears
- **AND** all members share one case-insensitive alphabetical list

#### Scenario: Reselecting a designer module
- **WHEN** the developer reselects a module with a designer half after its code symbols change
- **THEN** the current code symbols replace the previous ones alongside its controls and root properties

Forms are measured in [the Object Browser oracle](../../../docs/vb6-fidelity-oracle/the-object-browsers-library-list.md#a-forms-members-in-the-object-browser-2026-11-21-1968-design-time-ide-sp6);
arrays, menus and UserControls are measured in the same page's section on a control array, menus, a UserControl and a
class module ([oracle page](../../../docs/vb6-fidelity-oracle/the-object-browsers-library-list.md), from #1968).
PropertyPage uses the same collection policy as a reasoned extension, not a measured VB6 claim.
Root methods await member tables (#5293).

### Requirement: Plain modules and class modules retain code-only lists
Plain modules and class modules SHALL retain their code-only lists.

#### Scenario: Selecting a module with a code-only list
- **WHEN** the developer selects a plain module or a class module
- **THEN** the module retains its code-only list

### Requirement: Library selection survives removal and reopening
When a selected library is removed, the browser SHALL select All Libraries and keep its class list,
member list and navigation history consistent with that selection. During File > Open Project or Reload
from Disk, it SHALL restore a returning library with the same name and kind (project or reference).
Remembered selection SHALL expire when the reload finishes or the developer selects another library.
This is HexIDE's selection policy (#4101), not a measured claim about VB6.

#### Scenario: A selected reference is removed
- **WHEN** the selected reference library is removed
- **THEN** All Libraries is selected and its classes are shown
- **AND** removed classes and members cannot be revisited through history

#### Scenario: Reopening restores a library that still exists
- **WHEN** a project is reopened with the selected project or reference library still present
- **THEN** the library of the same name and kind is selected again

#### Scenario: A removed reference returns later
- **WHEN** reopening finishes without the selected reference and that reference is added later
- **THEN** All Libraries remains selected

### Requirement: The browser SHALL show everything visible to the project
The browser SHALL present the project's own forms, modules and classes, the runtime control library, the
built-in language functions, and the types in any referenced library, and SHALL allow narrowing to one
library at a time.

#### Scenario: Browsing everything
- **WHEN** the browser is opened
- **THEN** types from the project, the runtime library, the built-in functions and referenced libraries are all reachable

#### Scenario: Browsing the Form class
- **WHEN** the developer browses `Form` in the `VB` library
- **THEN** the browser SHALL list its 64 properties, 22 methods and 31 events in case-insensitive alphabetical order
- **AND** the names and kinds SHALL match the [SP6 measurement](../../../docs/vb6-fidelity-oracle/the-object-browsers-library-list.md#the-vb-librarys-form-class-2026-11-22-5293-design-time-ide-sp6) for #5293
- **AND** UserControl and PropertyPage SHALL retain their existing property/event listing

#### Scenario: Narrowing to one library
- **WHEN** the developer selects a single library
- **THEN** only that library's types are listed

#### Scenario: Project membership or names change
- **WHEN** a form or module is added, removed or renamed, or its project is renamed
- **THEN** the browser SHALL update the project library and its sorted class list, respecting the current filter
- **AND** removed classes SHALL no longer be reachable through navigation history

The value is in the union. A developer asking "what can I call here" does not care which of those four
sources answers, and a browser covering only the project's own code would answer the easy question while
leaving the one they actually opened it for. Narrowing exists because the union is large enough to be worth
filtering once you know where you are looking.

### Requirement: The library dropdown keeps All Libraries first
The library dropdown SHALL keep `<All Libraries>` first, followed by every library,
including the focused project's own library, in case-insensitive alphabetical order. Reordering SHALL
preserve the selected library.

#### Scenario: Opening the browser with multiple libraries
- **WHEN** the browser is opened
- **THEN** the library dropdown keeps `<All Libraries>` first, followed by every library,
  including the focused project's own library, in case-insensitive alphabetical order

#### Scenario: Reordering libraries with a selection
- **WHEN** the libraries are reordered
- **THEN** reordering preserves the selected library

This order was measured in VB6 SP6 in [#4113](https://github.com/hexide-io/HexIDE/issues/4113).

### Requirement: Intrinsic control classes use their unqualified class names
The runtime control library SHALL use the unqualified class name from each component's VB type name,
rather than its default instance-name prefix, for listing, search, member headings and membership.

#### Scenario: Browsing an intrinsic control class
- **WHEN** the developer browses the VB library or searches for `CommandButton`
- **THEN** the class is listed as `CommandButton`, rather than `Command`

### Requirement: The browser retries loading built-in symbols when a language server becomes ready
The browser SHALL retry loading an unloaded VBA library showing a status row when a language server
becomes ready, without requiring the developer to reselect a library.

#### Scenario: A server starts after the browser opens
- **GIVEN** the VBA library shows a status row because no capable server was running
- **WHEN** a server offering built-in symbols becomes ready
- **THEN** the VBA library loads those symbols automatically
- **AND** they appear under VBA or All Libraries without changing the selected library

### Requirement: Component libraries SHALL be browsable on every desktop platform
The browser SHALL list in-box component libraries from project lines and form headers, once per project
alongside matching references, using each library's own name and existing alphabetical ordering. It SHALL
follow component, form and project removals.

#### Scenario: Both reference kinds name a library
- **WHEN** a project names the same in-box library on `Reference=` and `Object=` lines
- **THEN** the browser lists it once for that project, using the reference entry
- **AND** it follows the measured VB6 order: `<All Libraries>` first, then all libraries, including the project, alphabetically ignoring case ([#4113](https://github.com/hexide-io/HexIDE/issues/4113))

#### Scenario: A form brings a component library
- **WHEN** a form declaring an in-box library in its header is added
- **THEN** that library is listed
- **AND** deleting the form removes it if no remaining project reference or form names it

### Requirement: In-box component libraries use type metadata or declared classes and member tables
Loading SHALL use the type-library service, falling back to the library's declared class names (including its control
catalogue), each once, and existing component or library-class member tables. Fallback properties SHALL use their code
names and omit designer-only rows. Component lookup SHALL use the runtime's shared catalogue of modelled in-box
controls, including those outside the toolbox.
Both paths SHALL label HexIDE-only members with the localized origin description.

#### Scenario: A component-only library without a registered OCX
- **GIVEN** the project names MSCOMCTL.OCX only on an `Object=` line
- **WHEN** its type-library metadata is unavailable
- **THEN** MSComctlLib is selectable, with ProgressBar and its Increment member
- **AND** Increment is described as HexIDE's own extension
- **AND** TreeView, TabStrip, Toolbar, Node and ListItem are listed as classes (#4029)
- **AND** TreeView supplies its component properties and events
- **AND** its Name property is listed as `Name`, with no parenthesized designer rows

#### Scenario: Type metadata is available
- **WHEN** a component library's type metadata can be read
- **THEN** the shared type-library service supplies its classes and members
- **AND** HexIDE-only members are added with their localized origin description

### Requirement: Third-party component libraries load by GUID and version
Third-party component libraries named on project lines or in form headers SHALL also be listed, once per
project, and loaded by GUID and version through the same service. Each SHALL use its type library's
metadata name, or its OCX file name without the extension and a metadata-unavailable entry when the
metadata can't be read (#4037).

#### Scenario: A third-party component with readable metadata
- **WHEN** a project names a third-party library only as a component
- **THEN** its type-library name, classes and members are available through the shared service
- **AND** loading requires no file path

#### Scenario: A third-party component without readable metadata
- **WHEN** a component's library is unregistered or the platform cannot read its metadata
- **THEN** it remains listed under its OCX file name without its extension, with a metadata-unavailable entry

### Requirement: Missing class or library metadata is explained in the browser
A class with no member list SHALL remain listed and show a localized message
in its members pane explaining that its type library is required.
A library with neither type metadata nor declared classes
SHALL show a localized, parenthesized type-metadata-unavailable placeholder in its class list.

#### Scenario: A declared class has no member list
- **WHEN** a library's type metadata is unavailable and a declared class has no existing member list
- **THEN** selecting that class shows one localized line explaining that its type library is required
- **AND** the browser invents no members

#### Scenario: A reference library has no available classes
- **WHEN** a reference library has neither type metadata nor declared classes
- **THEN** its class list contains one localized type-metadata-unavailable placeholder (#4100)
- **AND** the placeholder retains its parentheses

### Requirement: Browser rows SHALL show themed kind icons
The classes, members and workspace search results SHALL show cached images from the icon factory,
using the keyed Fluent geometries and active theme ink. Forms, modules, class modules and enums SHALL
have class-kind icons; methods, properties, events, constants and enum members SHALL have member-kind
icons, with a generic icon for unknown kinds. The description and copied signature SHALL contain the
member signature without an icon prefix.

#### Scenario: Browsing or searching for a property
- **WHEN** a property appears in the members list or workspace search results
- **THEN** both lists use the same themed property image beside its name
- **AND** selecting and copying its signature produces only the signature text

### Requirement: Selecting a type SHALL show its members, and selecting a member SHALL describe it
Selecting a type SHALL list its members; selecting a member SHALL show its signature and what it belongs to,
along with any description available for it. The owning-type label SHALL be localized, with the library
and class names substituted into the selected language’s format.

#### Scenario: Selecting a type
- **WHEN** the developer selects a type
- **THEN** its members are listed

#### Scenario: Selecting a member
- **WHEN** the developer selects a member
- **THEN** its signature and owning type are shown, with a description where one exists

The two-step shape is the whole interaction: narrow to a type, scan its members, read one. The description
is what makes the last step worth taking — a member name alone rarely answers the question, and the
signature is what the developer is about to type.

### Requirement: The member list SHALL reflect the current state of the code
Members shown for a type in the project SHALL reflect that type's code as it currently stands, including
procedures added since the browser was last opened or the type last selected.

A browser that answers from a stale snapshot is worse than one that is slow, because it answers confidently
and wrongly: the developer adds a procedure, goes looking for it, does not find it, and concludes they made
a mistake somewhere else. The failure is silent and it points away from the real cause.

#### Scenario: A procedure added after the type was last viewed
- **WHEN** a procedure is added to a type and that type is selected in the browser
- **THEN** the new procedure appears in the member list

#### Scenario: A project module has no server symbols
- **WHEN** the selected project module's server returns no symbols, or no server is running
- **THEN** the browser SHALL list declarations from that module's loaded text using the same VB-family collector as Add Watch (#4401)
- **AND** collected declarations SHALL use the existing symbol-to-member mapping and whole-file navigation coordinates
- **AND** a nonempty server answer SHALL remain authoritative

### Requirement: Double-clicking a member in the project SHALL open it at its definition
Double-clicking a member belonging to the project SHALL open its containing document and position the caret
at that member's declaration. Double-clicking a member of an external library SHALL do nothing.

Opening the file is only half the job — in a module of any size, landing at the top means the developer
still has to search for the thing they just double-clicked, which is the work they were trying to skip.
External members have no source to open, so doing nothing is the honest response.

#### Scenario: Double-clicking a member of the project
- **WHEN** the developer double-clicks a member defined in the project
- **THEN** its document opens with the caret at that member's declaration

#### Scenario: Double-clicking an external member
- **WHEN** the developer double-clicks a member from a referenced library
- **THEN** nothing happens

### Requirement: The browser SHALL support searching across libraries
The developer SHALL be able to search by substring, matching case-insensitively across every library rather
than only the one currently selected, and SHALL be able to return to browsing.

Search is used when the developer does not know where something lives — which is precisely when scoping the
search to the library they happen to have selected guarantees a miss. Searching everything is the only
behaviour that answers the question being asked.

#### Scenario: Searching for a name
- **WHEN** the developer searches for a substring
- **THEN** matches from every library are listed, regardless of which library was selected

#### Scenario: Clearing the search
- **WHEN** the search is cleared
- **THEN** the browser returns to browsing

### Requirement: The browser SHALL keep a navigation history
The browser SHALL allow moving back and forward through previous selections within the session.

Browsing is exploratory — the developer follows a type, finds it is not the one they wanted, and needs to
get back to where they were. Without history that means reconstructing the path by hand, which is enough
friction to stop them exploring.

#### Scenario: Going back
- **WHEN** the developer moves back after changing selection
- **THEN** the previous selection is restored

### Requirement: The browser SHALL close on Escape
Pressing Escape while the browser has focus SHALL close it.

It is opened to answer one question and then it is in the way. Escape is what a developer presses to dismiss
something they opened deliberately, and requiring them to reach for the close control instead adds friction
to every single use.

#### Scenario: Dismissing the browser
- **WHEN** the developer presses Escape with the browser focused
- **THEN** it closes

### Requirement: The browser SHALL be a document rather than a floating child window
The browser SHALL be presented as a document in the IDE's document area, keeping its own title and close
control at all times.

This diverges from VB6 deliberately. There, the browser was a child window inside the main frame, and
maximising it lost its title bar and close button — a limitation of the window system it was built on rather
than anything anyone designed. Presenting it as a document means the shell always owns its chrome, so the
behaviour VB6 developers worked around cannot occur.

#### Scenario: Maximising the browser
- **WHEN** the browser is maximised
- **THEN** its title and close control remain available

### Requirement: The browser SHALL search the whole workspace, not only what it has loaded
Searching SHALL ask every running language server that offers workspace-wide symbol search, in addition to
filtering the libraries the browser already holds, and SHALL present those results with enough location
information to navigate to each one.

#### Scenario: Finding a procedure the browser never loaded
- **WHEN** the developer searches for a name a running capable server knows about
- **THEN** it is listed with the document and line it was found at

The browser holds *containers* — libraries, modules, forms, classes. The name a developer is hunting for is
usually a procedure inside one of them, which no filtering of the container list can reach because the
browser never held it. A server that can find it has no other way to be asked.

### Requirement: Activating a workspace search result opens its reported location
Activating a result SHALL open its document at the position the server reported.

#### Scenario: Opening a result
- **WHEN** the developer activates a search result
- **THEN** its document opens at the reported position

### Requirement: An empty workspace search explains why no result is shown
When no result can be shown, the browser SHALL say which of these is the case: no server has started, no
running server offers the search, nothing matched, or the search failed.

#### Scenario: Searching before anything has started
- **WHEN** the developer searches with no language server running
- **THEN** the browser says no server has started, rather than that nothing matched

#### Scenario: Searching where no server offers it
- **WHEN** every running server declines workspace-wide search
- **THEN** the browser says so, and asks none of them

#### Scenario: A search that genuinely finds nothing
- **WHEN** a capable server is asked and returns no symbols
- **THEN** the browser says nothing matched, naming the query

That distinction is not presentation. Servers start lazily — one starts when a document of its language is
opened, because that is the first moment the language is known to be present — so a search run before any
code is open reaches nobody and comes back empty. So does a search against a server that never offered the
feature. Reporting either as "nothing matched" answers the developer's question confidently and wrongly, and
points them away from the reason.

### Requirement: Browser inputs and lists have localized automation names
The library selector, search field, search-results list, class list and member list SHALL expose distinct,
localized automation names describing their purpose.

#### Scenario: Identifying browser controls
- **WHEN** a screen reader or automation caller inspects the Object Browser
- **THEN** each input and list is named in the selected IDE language
- **AND** the class and member lists can be distinguished without positional indices

### Requirement: Reference files SHALL load only from local paths without registration
The Object Browser SHALL use the shared type-library `IsLocalPath` check before checking file existence
or reading a reference by path. UNC, device and non-fully-qualified paths SHALL be treated as unavailable,
with a diagnostic log naming the reference. File loads SHALL use `LoadTypeLibEx` with `REGKIND_NONE`, so
browsing a library cannot register it. This intentionally avoids VB6's unsafe remote-loading behaviour.

#### Scenario: A reference names a remote or device path
- **WHEN** a reference's library path is a UNC or device path
- **THEN** neither the existence check nor the type-library reader is called for that path
- **AND** its metadata is unavailable and the refusal log names the reference

#### Scenario: A reference names a local file
- **WHEN** a reference names an existing fully qualified local file accepted by the shared check
- **THEN** the browser reads its types without registering the library

### Requirement: Live localization of browser status text

The browser SHALL refresh cached localized status entries, the VBA globals class name and HexIDE
extension descriptions when the IDE language changes, on the UI thread, preserving the selected
library and class. It SHALL clear or re-resolve the last search status without rerunning the search.

#### Scenario: Switch language with a cached library selected
- **GIVEN** a loaded reference library or VBA library with localized status text
- **WHEN** the developer switches the IDE language
- **THEN** every keyed status entry and extension description shows the new language immediately
- **AND** the VBA globals name and members header use the new language
- **AND** the selected library and class remain selected
- **AND** the search status is cleared or translated without another search
