## MODIFIED Requirements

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

The bundled server is contributed in code by the provider that bundles it, which registers it under an identifier its
grant reserves (#6215). A user entry for a reserved identifier that omits required fields SHALL be kept and layered over
that server each time it registers, exactly as over a default, and a complete one SHALL replace it as above. Until the
server registers, and again once it's withdrawn, the connections view SHALL say the entry is waiting for it, naming who
registers it.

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

#### Scenario: A user's adjustment changes what runs
- **WHEN** a user entry for the bundled server's identifier writes another command, arguments, environment or endpoint
- **THEN** the server is announced as running a command not run before, as an adjusted default is

#### Scenario: The provider isn't there
- **WHEN** a user entry adjusts the bundled server and no provider registers it, as with `--no-provider`
- **THEN** the connections view says the entry is waiting for `hexide.basic`, and nothing else is reported

### Requirement: An add-in SHALL be able to contribute a server, which the configuration outranks
An add-in SHALL be able to contribute a language server while the IDE runs, described as an entry of the
configuration file is, and the IDE SHALL check it as it checks one, launch it, route documents to it and list it as
it does a configured server. The Language Servers window SHALL name the add-in that contributed it. An identifier the
configuration already names, enabled or not, SHALL keep its configured entry; the contribution SHALL NOT be added, and
a configuration problem SHALL say so.
The one exception is the server an owner registers under an identifier its grant reserves for it (#6215): the
configuration replacing it or switching it off is the user's choice, not a clash, so it SHALL be refused with no
configuration problem beyond the one switching it off already gives.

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

#### Scenario: The configuration replaces the bundled server
- **WHEN** the provider registers the bundled server and a complete user entry carries its identifier
- **THEN** the configured entry is kept, the provider's is not added, and no configuration problem is raised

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
- **AND** configuration entries have no add-in id, and the bundled server has its provider's (#6215)
