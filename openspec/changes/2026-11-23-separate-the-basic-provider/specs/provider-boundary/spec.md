## Purpose
Keep the boundary between the IDE and the Basic provider visible and shrinking while the provider moves out
of the tree (#3411).

## ADDED Requirements

### Requirement: Product references into the provider are listed
The IDE's product assemblies SHALL reference the Basic provider's assemblies only where a committed list in
the repository names the reference. The list SHALL name each referenced provider type, each assembly
reference, each project reference and each internals grant that crosses the boundary. The repository's tests
SHALL fail when a product assembly has a reference into the provider that the list doesn't name, and the
failure SHALL name the reference.

#### Scenario: A new reference into the provider
- **WHEN** a change makes a product assembly reference a provider type that the list doesn't name
- **THEN** the tests fail, naming the product assembly and the provider type
- **AND** the failure says to move the code into the provider or behind a shared contract

#### Scenario: A project added to the tree
- **WHEN** a project file is added that the guard doesn't classify
- **THEN** the tests fail, naming the project

### Requirement: The list can only shrink
The list SHALL name only references that exist. The repository's tests SHALL fail when the list names a
reference that no product assembly makes any more, and the failure SHALL name the row to delete. The tests
SHALL NOT write the list themselves.

#### Scenario: A slice removes a reference
- **WHEN** a change moves code so that a listed reference no longer exists
- **THEN** the tests fail until the change also deletes that row from the list

### Requirement: Provider registrations only add
A provider SHALL contribute to the IDE only through registrations that add. A registration naming a key,
resource, command, component or project type that the IDE or another provider already holds SHALL be refused,
and the refusal SHALL be logged, naming both owners.

#### Scenario: A second registration of an existing key
- **WHEN** a provider registers a resource whose key the IDE already holds
- **THEN** the registration is refused and logged, naming the IDE and the provider
- **AND** the IDE's own value is unchanged

### Requirement: A provider's strings come only from its own pack area
A provider's resource dictionaries SHALL NOT supply a localization string key or a theme key. Its strings SHALL
come only through its own language pack area, which SHALL be refused any key the IDE or another provider holds.
Nothing a provider registers SHALL replace a resource that the add-in consent and trust dialogs read.

#### Scenario: A provider's strings name a consent dialog's string
- **WHEN** a provider's language pack area or resources include a key that a consent or trust dialog reads
- **THEN** that key is refused
- **AND** the dialog shows the IDE's own text

#### Scenario: A provider's own strings
- **WHEN** a provider's language pack area supplies keys that no one else holds
- **THEN** the IDE shows the provider's text for them

### Requirement: A bundled provider registers as any add-in does
A provider's registrations SHALL go through the same host interface that an add-in receives once it has passed
consent. No registration point SHALL exist outside that interface. A first-party or bundled provider SHALL use the
same calls, and meet the same checks, as a third-party one (#5616, #6206).

#### Scenario: The bundled Basic provider starts
- **WHEN** the IDE starts the bundled Basic provider
- **THEN** the provider registers its contributions through the host interface an add-in receives
- **AND** each registration meets the same checks a third-party add-in's would

### Requirement: A registration beyond a plain control needs the provider's grant
The IDE SHALL keep, in its own source, a grant naming the owners that may register resources, a language pack area, or a
component whose role is not `Control` or that is a container. A registration of any of these from an owner the grant
doesn't name SHALL be refused, and the refusal SHALL be logged, naming the owner and what it tried to register. While the
provider is composed from `HexIDE.Desktop`, the grant SHALL name that composition and nothing else.

#### Scenario: An add-in registers a form component
- **WHEN** an add-in the grant doesn't name registers a component whose role is `Form`
- **THEN** the registration is refused and logged, naming the add-in and the component
- **AND** the designer offers no such component

#### Scenario: An add-in registers a container
- **WHEN** an add-in the grant doesn't name registers a component that is a container
- **THEN** the registration is refused and logged

#### Scenario: The bundled provider registers its form component
- **WHEN** the provider, composed from `HexIDE.Desktop`, registers a component whose role is `Form`
- **THEN** the registration succeeds

### Requirement: The designer's calls into a component class are contained
The form designer SHALL ask a registered component class for a designer root's title-bar icon only when that class is
the root's, and SHALL never ask a control placed on the root. A throw, or a missing answer, from a class's designer
contract SHALL be logged and SHALL answer as a class without the contract does, and the designer SHALL stay usable
(#5633).

#### Scenario: A root window's class throws for its caption
- **WHEN** the designer asks a root window's class for its caption and the class throws
- **THEN** the title bar shows the generic window glyph
- **AND** the throw is logged as a warning the first time and at debug after that

#### Scenario: A control on the form answers the caption contract
- **WHEN** a control on the form has a class that answers the caption contract
- **THEN** the designer never asks it

### Requirement: A double-clicked control goes only where the designer can place and save it
Where a component class gives the bounds its control takes when its tool is double-clicked, the form designer SHALL
place the control there only if the bounds are finite, have no negative width or height, and each fit a whole number
of twips. Otherwise, or when the class throws, the designer SHALL log it and SHALL centre the control at its added
size, as it does for a class without the contract (#5681).

#### Scenario: A double-clicked control's class gives bounds the designer can't use
- **WHEN** a control's tool is double-clicked and its class gives bounds with a negative width
- **THEN** the control is centred on the form at its added size, as a class without the contract's is
- **AND** the class's failure is logged as a warning the first time and at debug after that

### Requirement: A container's pages are switched only with its class's check
The form designer and automation SHALL ask for pages only through the paged-container contract and only of a
container's class, and SHALL contain each call: a throw SHALL be logged and SHALL answer as a container without
pages does. Automation SHALL refuse a page switch whose check or page count throws, changing nothing, and SHALL NOT save
the form when the switch itself throws (#5742).

#### Scenario: A container's class throws checking a page switch
- **WHEN** automation is asked to switch a container's page and its class throws saying whether the page can be switched
- **THEN** the switch is refused and nothing is changed
- **AND** the throw is logged as a warning the first time and at debug after that

#### Scenario: A container's class throws while switching the page
- **WHEN** the class throws while switching the page automation asked for
- **THEN** the reply says the switch failed, and the form isn't saved

#### Scenario: A container's class throws loading its pages
- **WHEN** the designer opens a form and a container's class throws loading its pages
- **THEN** the form opens, and a click on the container still asks the class for the page under it

#### Scenario: A plain control's class implements the paged-container contract
- **WHEN** a form holds a control whose class implements the contract but isn't a container
- **THEN** neither the designer nor automation asks it for pages

### Requirement: A form declares only a library registered as offering the control's class
Where a control's class says which control library the control is in, the form designer SHALL write that library's
header line into the form only when the registry lists the library as offering the class. Any other answer SHALL be
logged and SHALL declare nothing. A throw from the class SHALL be logged, and the control SHALL be placed as for a class
without the contract (#5749).

#### Scenario: A class names a library that doesn't offer it
- **WHEN** a control is placed and its class names a library the registry doesn't list as offering that class
- **THEN** the control is placed and the form's header gains no line
- **AND** the answer is logged as a warning the first time and at debug after that

#### Scenario: A class throws saying which library its control is in
- **WHEN** a control is placed and its class throws saying which library the control is in
- **THEN** the control is placed and the form's header gains no line

### Requirement: Design positions come only from a granted owner's rules
The IDE SHALL take the units a control's position is shown and typed in, and the units a Line's endpoints are held in,
only from the positions service that an owner granted it registered, one at a time, and SHALL contain each call (#5758).

#### Scenario: An owner without the grant registers positions
- **WHEN** an owner whose grant doesn't cover design positions registers a positions service
- **THEN** the registration is refused, and positions keep coming from the provider's rules

### Requirement: An unusable answer about positions writes nothing
A throw from the positions service, or an answer that isn't finite, is a Width or Height below zero, names a unit VB6's
Properties window doesn't show, or gives a Line unit that isn't above zero, SHALL be logged and SHALL count as no answer.
Without an answer, a position SHALL be shown as the model holds it, a typed position SHALL be refused with nothing
changed, and a Line SHALL NOT be moved (#5758).

#### Scenario: The positions service throws
- **WHEN** the positions service throws while a position is shown, typed in, or a Line is moved
- **THEN** the position is shown as the model holds it, the typed value is refused and the control keeps its position,
  and the Line stays where it is
- **AND** the throw is logged as a warning the first time and at debug after that

#### Scenario: The positions service gives an unusable answer
- **WHEN** the service answers a typed position with pixels that aren't finite
- **THEN** the value is refused, the control keeps its position, and the answer is logged

### Requirement: A granted registration still only adds
A registration from an owner the grant names SHALL still only add: it SHALL be refused, and logged naming both
owners, where any key or component it carries is already held by the IDE or another owner, and no grant SHALL
cover a key the consent or trust views read. The detailed rules arrive with the add-in system's delta (#5415) and
the localization delta (#5453).

#### Scenario: The bundled provider registers a key the IDE holds
- **WHEN** the provider, composed from `HexIDE.Desktop`, registers a resource key the IDE already holds
- **THEN** the registration is refused and logged, naming the IDE as the holder

### Requirement: A language's editing helpers register only through the owned host
A language's editing helpers SHALL be registered only through the host interface an add-in receives, by an owner the
grant names for them, and the IDE's own host SHALL refuse them (#5403, #6179). No owner but the Basic provider SHALL be
granted them until that grant has been reviewed: a helper that never returns is waited for no longer than its time budget,
but isn't stopped (#6180), and the contract is shaped for the VB family (#6179).

#### Scenario: An owner the grant doesn't name registers editing helpers
- **WHEN** an add-in the grant doesn't name registers editing helpers, through the host interface
- **THEN** the registration is refused and logged, and its helpers are never asked

#### Scenario: A developer-unsigned package names itself the Basic provider
- **WHEN** a developer-unsigned package whose id is `hexide.basic` registers editing helpers
- **THEN** the registration is refused, whatever else its origin claims

### Requirement: An editing helper's answer is checked before it's used
The IDE SHALL copy each answer a registered editing helper gives before anything uses it, inside the same containment
as a throw, and SHALL keep only what it can use: parentheses at offsets inside the text, in offset order; ranges of
inactive lines that start inside the text, cut at its last line; and declarations with a name and both ranges inside
the text, their children copied only as deep as a declaration tree is walked (#6179).

#### Scenario: The bracket reader answers a parenthesis past the end of the text
- **WHEN** the registered bracket reader answers a parenthesis at an offset past the end of the text, out of order
- **THEN** that parenthesis is dropped, and the rest are coloured in offset order

#### Scenario: A declaration tree holds itself
- **WHEN** the registered declaration reader answers a symbol that is its own child
- **THEN** the answer is copied to a fixed depth, and the Object Browser lists a finite tree

### Requirement: A language's editing helpers only add
A registration naming a language id another owner already serves SHALL be refused whole and logged, naming both owners.

#### Scenario: A second owner registers a language that is already served
- **WHEN** an owner registers editing helpers for a language id another owner serves
- **THEN** the registration is refused and logged, naming both owners
- **AND** none of the languages it named is served by it

### Requirement: A language with no editing helpers gets none of them
The code window, the archive view, the Object Browser and the Watch dialog SHALL ask for a document's editing helpers by
its language id. A language with none registered SHALL get no greyed `#If` branches, no coloured brackets and no
declarations, as a plain-text file has. Every VB-family project's members SHALL be asked for as `vb6`.

#### Scenario: A VBA project's module is opened
- **WHEN** a module of a VBA or RDCore project is opened in the code window
- **THEN** its brackets and greying come from the helpers registered for `vb6`

#### Scenario: Nothing is registered for the language
- **WHEN** the Watch dialog lists a module's procedures and nothing is registered for `vb6`
- **THEN** it lists none for that module

### Requirement: An editing helper's throw answers as no helper
A throw from a registered editing helper SHALL be logged, naming its owner, and that call SHALL answer as though no
helper were registered. The registration SHALL stay. The first throw from each helper SHALL be logged as a warning and
later ones at debug, with what a project's target and server say about its `#If`s counted apart from the greying.

#### Scenario: The bracket reader throws on an edit
- **WHEN** the registered bracket reader throws while the code window colours a line
- **THEN** the throw is logged, and that line's brackets are drawn uncoloured
- **AND** the next call asks the reader again

### Requirement: An editing helper has a time budget
A call to a registered editing helper SHALL be waited for no longer than 10 seconds, reading its whole answer included. A
call that runs over SHALL answer as though no helper were registered, and its late answer SHALL NOT be used, since the text
may have changed. A helper that can be told to stop SHALL be told when its caller stops waiting, and HexIDE's own greying
SHALL stop then (#6180).

#### Scenario: A module's #If stalls the greying
- **WHEN** a module is opened whose `#If` keeps the greying helper busy past 10 seconds
- **THEN** the window goes on with none of its branches greyed, and the helper stops
- **AND** its brackets are coloured as before

#### Scenario: A helper's list never ends
- **WHEN** a registered helper answers a list whose reading never finishes
- **THEN** the caller stops waiting at 10 seconds, as for a call that never returns

### Requirement: An editing helper that ran over is left alone
A helper that ran over its time budget SHALL NOT be asked again until that call has returned and a minute has passed,
whatever document asks. The owner's other helpers SHALL go on answering, and so SHALL what a project's target and server say
about its `#If`s, which a window reads once as it opens. The first call to run over SHALL be logged as a
warning naming the owner and the helper, and later ones at debug (#6180).

#### Scenario: Typing while a helper is stuck
- **WHEN** the developer types in a window whose bracket helper ran over and hasn't returned
- **THEN** each edit draws at once with its brackets uncoloured, and the helper isn't asked again
- **AND** once it has returned and a minute has passed, the next edit asks it again

#### Scenario: Another module is opened after one ran over
- **WHEN** a second module is opened within a minute of the greying helper running over on the first
- **THEN** its branches are left ungreyed until it is edited after that minute, or opened again
- **AND** when they are greyed, it's for its project's own target

### Requirement: Withdrawing editing helpers doesn't wait on the UI thread
Withdrawing a language's editing helpers SHALL NOT wait on the UI thread, since the add-in registry withdraws them under
its lock. An open code window SHALL read its brackets and greying again in a job posted to the UI thread after the
withdrawal returns.

#### Scenario: The owner is disabled from another thread while a code window is open
- **WHEN** the helpers' owner is withdrawn from a thread other than the UI thread, with a code window open
- **THEN** the withdrawal returns without waiting on the UI thread
- **AND** the posted refresh then draws the window's brackets uncoloured and its branches ungreyed

### Requirement: The run engine registers only through the owned host
The engine that runs projects SHALL be registered only through the host an add-in receives, by an owner the grant names
for it. The IDE's own host SHALL refuse it, and a second engine SHALL be refused while one is registered, logged naming
both owners. It SHALL be a member of the host interface (#5616, #6206). While one engine serves every project and its
questions have no time budget, no owner but the Basic provider SHALL be granted it (#5619, #6206).

#### Scenario: An owner the grant doesn't name registers an engine
- **WHEN** an add-in the grant doesn't name registers a run engine, through the host interface
- **THEN** the registration is refused and logged, and the add-in's factory never runs

### Requirement: A run engine's throw answers as no engine
A throw from the run engine SHALL be logged, naming its owner, and that call SHALL answer as the IDE answers with no
engine. The engine SHALL stay registered.

#### Scenario: A start the engine throws on
- **WHEN** the engine throws as a project starts
- **THEN** the throw is logged, and the IDE is not left in Run mode

### Requirement: The designer asks only the registered run engine
The form designer SHALL preview a form, and SHALL learn which carried controls run, only by asking the registered run
engine through the IDE's forwarder, with its containment. With no engine, one being withdrawn, or one that doesn't
answer, it SHALL preview nothing and SHALL show every carried control as unsupported. A throw SHALL be logged naming the
engine's owner, and a preview's throw SHALL be shown in the box a refused preview is shown in (#5633).

#### Scenario: The engine throws as a form is previewed
- **WHEN** the engine throws as the designer asks it to preview a form
- **THEN** no window opens, the throw is logged naming the engine's owner, and its message is shown

### Requirement: The designer's previews and labels follow the engine
An engine SHALL close the previews it opened when it's withdrawn, and the designer SHALL ask again which carried
controls run once an engine comes or goes (#5633).

#### Scenario: The engine is withdrawn while a preview is open
- **WHEN** the engine is withdrawn with one of its previews open
- **THEN** the preview closes
- **AND** each carried control the engine ran is shown as unsupported

### Requirement: Withdrawing the run engine doesn't wait on the UI thread
Withdrawing the engine SHALL NOT wait on the UI thread, since the add-in registry withdraws it under its lock. A program
the engine is running SHALL be ended as End ends it, on the UI thread, after the withdrawal returns.

#### Scenario: The owner is disabled while its program is paused at a breakpoint
- **WHEN** the engine's owner is disabled from another thread while a program is paused at a breakpoint
- **THEN** the disable returns without waiting on the UI thread
- **AND** the program then ends, and the IDE leaves Run mode

### Requirement: A reserved project type takes its identity from the grant
The grant SHALL be able to reserve a project type: an identity, its project and group files, and its member formats.
Only the grant's owner, registering exactly those files, SHALL get that identity, and its projects SHALL carry it. Any
other registration of those files or that identity SHALL be refused and logged, whatever the load order. The identity
SHALL NOT change who is trusted: disabling, consent and launches SHALL go by the owner (#5625).

#### Scenario: The provider registers VB6's type
- **WHEN** the provider, composed from `HexIDE.Desktop`, registers a type for exactly `*.vbp` and `*.vbg`, with a format
- **THEN** VB6's projects carry `hexide.vb6` and "Visual Basic 6.0", as before
- **AND** the type's owner stays `hexide.basic`

#### Scenario: The provider registers part of VB6's files
- **WHEN** the provider registers a type for `*.vbp` alone, or for VB6's files and others
- **THEN** the registration is refused and logged, naming the provider and VB6's identity

#### Scenario: An add-in takes VB6's identity
- **WHEN** an add-in whose id is `hexide.vb6` registers a project type for any files
- **THEN** the registration is refused and logged

#### Scenario: The IDE starts without VB6
- **WHEN** the IDE starts with `--no-vb6`
- **THEN** the provider's registration of VB6's type registers nothing, and its other registrations go ahead

### Requirement: A project type's maker comes only with its project type
What makes a project type's programs, File > Make's and Make with VB6's, SHALL be given only on the project type it
makes, by an owner whose grant names that type, and the registry SHALL decide which type that is. A type whose maker is
refused SHALL be refused whole, with none of the maker's code run. A maker for a type one already serves SHALL be
refused, logged naming both owners. Withdrawing the type SHALL withdraw its maker (#5621, #6188).

#### Scenario: A type whose owner isn't granted its maker
- **WHEN** an add-in whose grant names no maker for its type registers that type with a maker
- **THEN** the type is refused and logged, nothing of it is registered, and its maker is never asked

### Requirement: Only the Basic provider is granted a maker while the toolchain is VB6's
While the toolchain contract has VB6's toolchain's shape and is captioned with HexIDE's own keys, no owner but the Basic
provider SHALL be granted a maker. When that contract is reshaped for a second owner, its captions SHALL come from that
owner's granted language-pack keys, never HexIDE's own (#6188).

#### Scenario: A grant table naming another owner's maker
- **WHEN** a build's grant table names a maker for an owner other than the Basic provider
- **THEN** a test fails, naming the reshape the toolchain contract needs first

#### Scenario: A second maker for VB6's projects
- **WHEN** an owner whose grant names VB6's type registers a maker while another owner's maker serves it
- **THEN** the registration is refused and logged, naming both owners, and the first maker stands

#### Scenario: No maker for a project's type
- **WHEN** no maker is registered for the focused project's type
- **THEN** File > Make, Make Project Group, Make with VB6 and Start with VB6 are unavailable

### Requirement: A maker's throw fails the make
A throw from a maker or its toolchain SHALL be logged, naming its owner. A make it throws in SHALL be reported as failed,
and no program SHALL be reported as made. A question the IDE asks it, such as whether its toolchain is installed, SHALL
answer as with no maker. The IDE SHALL stay usable, and the maker SHALL stay registered.

#### Scenario: A maker throws while writing the program
- **WHEN** the maker throws while File > Make writes the program
- **THEN** Make reports that it failed, the files it repointed are put back, and nothing is reported as made

### Requirement: Withdrawing a maker doesn't wait on the UI thread
Withdrawing a maker SHALL NOT wait on the UI thread. From the moment its handle is disposed it SHALL be asked nothing
more, and the commands that make a program SHALL be asked again on the UI thread.

#### Scenario: The provider is disabled from another thread
- **WHEN** the add-in registry withdraws the provider's maker under its lock, from a thread other than the UI thread
- **THEN** the withdrawal returns at once, and File > Make is unavailable once the UI thread has run

### Requirement: The compiler Make with VB6 starts comes from the user's machine
The executable Make with VB6 and Start with VB6 start SHALL come from the user's own setting, `VB6_EXE`, or else VB6's
install folders, and never from anything a project names.

#### Scenario: A project names another program
- **WHEN** a project's file names another program in any line
- **THEN** Make with VB6 starts the compiler the user's machine names, and nothing the project named

### Requirement: The bundled language server's id and priority are the grant's
The grant SHALL be able to reserve a language server id for a server HexIDE bundles. No add-in SHALL register a server
under a reserved id, compared without regard to case, except the grant's owner under exactly that id, giving the bundled
priority. No add-in SHALL give any other server the bundled priority. A refusal SHALL come before the server is added,
and SHALL name the add-in (#6215).

#### Scenario: The grant table
- **WHEN** the grant table is read while the provider is composed from `HexIDE.Desktop`
- **THEN** only the provider's grant reserves a language server id, and the id is `hexide.vb6`

#### Scenario: An add-in registers a server under the bundled id
- **WHEN** an add-in the grant doesn't name registers a language server as `hexide.vb6`
- **THEN** the registration is refused, naming the add-in, and no server is added

#### Scenario: An add-in registers the bundled id in another case
- **WHEN** an add-in registers a language server as `HEXIDE.VB6`
- **THEN** the registration is refused, naming the add-in, as HexIDE's own package ids are refused in any case

#### Scenario: An add-in gives its server the bundled priority
- **WHEN** an add-in registers a language server under its own id with the bundled priority
- **THEN** the registration is refused, naming the add-in

### Requirement: The bundled server is told apart by its reserved id alone
Routing SHALL treat a server as the one HexIDE bundles only when its id is one the grant reserves, compared exactly, and
by no other name. A user's own server for that server's language, with a higher priority, SHALL displace it. It SHALL
NOT be taken as an add-in's own project server, even on the projects of the add-in that registered it (#6215).

#### Scenario: The user attaches their own VB6 server
- **WHEN** the provider owns a VB6 project, has registered the bundled server, and the user has attached a VB6 server of
  their own with a higher priority
- **THEN** the project's modules go to the user's server, and the bundled server isn't started for them

#### Scenario: A server under the bundled id in another case
- **WHEN** a server's id differs from `hexide.vb6` only in case
- **THEN** it's routed as any other server is, and gets none of the bundled server's treatment

### Requirement: Only a composed owner starts what it contributed without a package
A language server or debug adapter an add-in contributed SHALL start only while its owner's package is loaded, enabled
and consented to, and neither it nor its publisher is revoked. Only an owner HexIDE composes itself, which no manifest
can name, SHALL start one without a package. An owner with no loaded package, including one whose package was refused at
load, SHALL be refused, naming it. A package under the provider's id SHALL be checked as any package is (#6215).

#### Scenario: A package refused at load
- **WHEN** a server whose owner's package was refused at load is about to start
- **THEN** the start is refused, naming the owner, and the server's command never runs

#### Scenario: A package named after the provider
- **WHEN** a loaded package whose id is `hexide.basic` is disabled, unconsented or revoked, and its server is about to start
- **THEN** the start is refused, as for any package

#### Scenario: The composed provider
- **WHEN** the provider, composed from `HexIDE.Desktop`, starts a server it registered
- **THEN** the server starts

### Requirement: The bundled language server is the provider's registration
The VB6 language server HexIDE bundles SHALL be registered by the Basic provider, through the host an add-in receives,
after everything else it registers, and the configuration SHALL hold no default for it. A refusal of the server SHALL
NOT stop or undo the provider's other registrations. Until the provider is loaded as a package, its composition SHALL find
the server as the Language Servers window does (#6215).

#### Scenario: The user's configuration replaces the server
- **WHEN** a complete user entry carries `hexide.vb6` and the provider starts
- **THEN** the user's server runs, the provider's isn't added, and its run engine and the rest are registered

#### Scenario: No provider
- **WHEN** the IDE starts with `--no-provider`
- **THEN** no VB6 language server is registered, and a user's adjustment of `hexide.vb6` is reported as waiting
