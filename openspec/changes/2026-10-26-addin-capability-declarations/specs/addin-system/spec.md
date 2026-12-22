## ADDED Requirements

### Requirement: Capability declarations belong to the signed build
A capability-aware manifest SHALL contain a top-level `capabilities` array of unique, recognized,
case-sensitive identifiers, covered by its signature and manifest hash. Invalid declarations SHALL
be refused before code runs. An empty array SHALL declare none. Changed declarations SHALL require
fresh third-party consent keyed by manifest hash, never inherited by add-in identifier.

#### Scenario: Declaration changed without signing
- **WHEN** a package's declared capabilities change without updating its signature
- **THEN** signature verification fails and no package code runs

#### Scenario: A correctly signed update changes capabilities
- **WHEN** a third-party publisher signs a manifest with a changed capability list
- **THEN** the new manifest hash has no inherited consent from the previous build
- **AND** the user must consent before the updated build runs

#### Scenario: Explicitly declaring no capabilities
- **WHEN** a capability-aware manifest contains an empty capabilities array
- **THEN** it receives no declared host capabilities

### Requirement: A manifest that declares nothing gets no host capabilities
A manifest from before capability declarations, which has no `capabilities` field, SHALL still load after
the existing trust and consent checks, and SHALL receive no host capabilities. Each host call that needs a
capability SHALL be refused, naming the capability, until the package is repacked with a declaration. No
consent, signature or add-in identifier SHALL grant such a manifest full trust.

#### Scenario: An add-in written before declarations
- **WHEN** a schema-1 add-in with no capabilities field is allowed and loads
- **THEN** its request to read a project's source through the host is refused, naming `project.read`
- **AND** it was not offered a legacy full-trust option

#### Scenario: A project template
- **WHEN** an add-in that declares `ui.contribute` but not `project.write` registers a project template
- **THEN** the registration is refused, naming `project.write`, and the template is never offered

### Requirement: Host capability checks reflect declared consequences
The host SHALL gate project inspection, modification, execution, UI/navigation and language-server
contribution with the independent declarations `project.read`, `project.write`, `program.run`,
`ui.contribute` and `languageServer.contribute`. For capability-aware manifests, undeclared operations
SHALL be refused before reads or side effects, including older overloads. Cleanup SHALL remain available.
These checks SHALL NOT be described as in-process containment.

#### Scenario: An undeclared editor write
- **WHEN** an add-in with only project.read requests an editor content change
- **THEN** the host refuses it with the missing project.write capability identified
- **AND** no content changes

#### Scenario: A contribution that needs two capabilities
- **WHEN** an add-in that declares `project.read` but not `program.run` registers a debug launch
- **THEN** the registration is refused, naming `program.run`, and nothing is offered on the Run menu

#### Scenario: Independent add-in authority
- **WHEN** one add-in has consent for project.read and another has no such declaration
- **THEN** only the first can read source through the host

### Requirement: A refused host call says so
A host call refused for a missing capability SHALL return the refusal in its result where the result carries a reason, and
SHALL otherwise throw an exception that names the route and the capability. It SHALL NOT return an empty or successful
result. An add-in SHALL NOT be able to create that exception itself. The add-in's Options page SHALL say what it tried to do
and that it didn't declare it.

#### Scenario: Asking for diagnostics without declaring project.read
- **WHEN** an add-in that doesn't declare `project.read` asks for every diagnostic
- **THEN** the call throws, naming `project.read`, rather than returning an empty list

### Requirement: A refused host call never stops the IDE
A refusal that an add-in leaves unhandled SHALL be caught where the IDE called the add-in, and logged, so that what the IDE
was doing goes on. Anywhere else on the UI thread, it SHALL be logged and SHALL NOT end the IDE.

#### Scenario: A refusal inside a menu command
- **WHEN** an add-in's menu command makes a refused call and doesn't handle the exception
- **THEN** HexIDE keeps running, and the add-in's Options page shows the refusal

#### Scenario: A refusal inside an event handler
- **WHEN** an add-in's handler for a project event makes a refused call and doesn't handle the exception
- **THEN** every other add-in still hears the event

#### Scenario: A refusal while the add-in starts
- **WHEN** an add-in makes a refused call as it starts and doesn't handle the exception
- **THEN** it fails to load, everything it registered is taken out, and the other add-ins load

### Requirement: An add-in that isn't running holds no capabilities
An add-in that is turned off, has lost its consent or was revoked SHALL be refused every host call that needs a capability,
whatever its manifest declares, until it is running again.

#### Scenario: Reading a file after being turned off
- **WHEN** a user turns an add-in off, and code it left running asks for the active document
- **THEN** the call is refused

#### Scenario: Registering a command after being turned off
- **WHEN** a user turns an add-in off, and code it left running registers a command
- **THEN** the registration is refused, rather than succeeding and being taken out

### Requirement: An add-in SHALL NOT control another through the host
The objects an add-in's host returns SHALL be its own and SHALL offer only their documented interface. Turning any add-in on
or off, and withdrawing any consent, SHALL be refused to every add-in. An add-in that can't be given a host of its own SHALL
NOT be started.

#### Scenario: Turning another add-in back on
- **GIVEN** a user turned an add-in off
- **WHEN** another add-in asks the registry to turn it on
- **THEN** the request is refused, and it stays off

### Requirement: Consent and disclosure preserve declaration provenance
The IDE SHALL make the verified manifest hash and capability declarations available to consent and
information surfaces. It SHALL distinguish a legacy manifest with unknown capabilities from an explicit
empty declaration. Disclosure of observed host-mediated use SHALL distinguish declarations from use
and SHALL NOT imply that unobserved activity did not occur outside the host surface.

#### Scenario: Legacy information shown
- **WHEN** an information surface describes a manifest without a capability declaration
- **THEN** it identifies the declaration as absent rather than claiming the add-in needs no capabilities

#### Scenario: No host-mediated use recorded
- **WHEN** no use is recorded for a declared capability
- **THEN** the disclosure does not claim the add-in could not have exercised it directly
