## ADDED Requirements

### Requirement: A project SHALL be held while its code or its refusals are unanswered
HexIDE SHALL hold a project while any file of its code came from outside this computer and has not been allowed, or
while its project file, or its group's file, names a member that its load refused. A refused member SHALL be named as
the project's file wrote it, and nothing SHALL be read from where it points to decide whether to hold the project. An
answer about a refused member SHALL be kept against where its path leads, joined by text alone, never against its text.

#### Scenario: One downloaded module
- **WHEN** a project of which `Module1.bas` is marked as downloaded is opened
- **THEN** the project is held

#### Scenario: A member the load refused
- **WHEN** a project file names a module on another computer, and its load refused that module
- **THEN** the project is held, and nothing is read from that computer

#### Scenario: Two projects writing the same refused path
- **WHEN** two projects in different folders each write `Common\Shared.bas`, refused, and the developer allows one
- **THEN** the other is still held

### Requirement: A language server not HexIDE's own SHALL NOT start for, or be told about, a held project
While a project is held, a language server not HexIDE's own SHALL NOT start for it, and nothing its registration runs
before launch SHALL run for it. HexIDE SHALL NOT tell the server about the project's documents, its folders or any folder
holding or inside one, its files' creation, renaming, deletion or changes, or the project a workspace artefact is made or
imported for, and its process SHALL NOT start in the project's folder.

#### Scenario: Another VB6 server attached
- **WHEN** a held project's module opens, and an attached server claims `.bas`
- **THEN** that server is neither started nor sent the module until the developer allows it

#### Scenario: A server already running for another project
- **WHEN** a held project's module opens while an attached server runs for another project
- **THEN** the server is sent nothing about the module, and is told no folder of the held project

#### Scenario: A held project's file is saved
- **WHEN** a new module of a held project is saved, or a file in its folder changes, while an attached server runs
- **THEN** that server hears nothing of it

#### Scenario: A place the server chose to watch
- **WHEN** a running server registered a watch for an absolute place of its own, and a held project's file there changes
- **THEN** the server's own watch may report it: the server chose that place, and HexIDE reports nothing to it itself

### Requirement: A server told about a project that comes to be held SHALL be started again without it
When a running server not HexIDE's own was told about a project that then comes to be held, by one of its documents or
by the folder it started in, HexIDE SHALL stop that server and start it again only for what it may be told. A server
that only a held project's documents claim SHALL then wait. A person's Restart SHALL NOT start such a server either.

#### Scenario: A downloaded module joins
- **WHEN** a downloaded module is added to the only project whose modules an attached server has open
- **THEN** that server is stopped, and waits for the project's code-trust answer

#### Scenario: The server serves another project too
- **WHEN** a downloaded module is added to one project while an attached server also has another project's module open
- **THEN** that server is started again, and is sent only the other project's module

#### Scenario: Restart on a waiting server
- **WHEN** the developer chooses Restart on a server waiting for a project's code-trust answer
- **THEN** the server isn't started, and still says why it waits

### Requirement: HexIDE's own server SHALL serve a held project
HexIDE's own server, started as HexIDE locates it and with HexIDE's own arguments, SHALL serve a held project as it
serves any other. A configuration entry that reuses its name with any other command, arguments, environment or working
directory SHALL be treated as another server.

#### Scenario: The bundled server
- **WHEN** a held project's module opens
- **THEN** HexIDE's own server is sent the module

#### Scenario: A configuration entry reusing the bundled server's name
- **WHEN** the configuration's entry for HexIDE's VB6 server names a command of its own
- **THEN** that server waits as any other server does

### Requirement: HexIDE SHALL ask once as a held project's document opens
When a document of a held project opens and a server not HexIDE's own claims it, HexIDE SHALL ask whether it may read
the project's files, naming the servers, the project and each file that holds it, saying that a Yes doesn't let the code
run, with No as the default button. Readers and documents that wait together SHALL share one question. A waiting server
SHALL say so in the Language Servers window.

#### Scenario: Two servers claim the document
- **WHEN** two attached servers claim a held project's module as it opens
- **THEN** HexIDE asks one question, naming both

#### Scenario: The document opens on HexIDE's own server first
- **WHEN** a held project's module opens and the question is shown
- **THEN** HexIDE's own server has already been sent the module

#### Scenario: Waiting is shown
- **WHEN** a server is held for a project before it has started
- **THEN** the Language Servers window says it is waiting for the project's code-trust answer

### Requirement: A question passed over SHALL be asked once the other is answered
While another code-trust question is up, HexIDE SHALL NOT ask the language-server question: the server SHALL wait
unasked, without that counting as a No, and HexIDE SHALL ask once that question is answered.

#### Scenario: The run question is up
- **WHEN** a held project's module opens while HexIDE is asking whether to run its code
- **THEN** HexIDE asks nothing more until that question is answered, and the server waits

### Requirement: The language-server answer SHALL grant only what it asked
A Yes SHALL let language servers be told about the project for the rest of the session, and SHALL NOT let its code run.
A Yes to running the code SHALL also let language servers be told about the files it allowed. A No SHALL hold for the
rest of the session, until another file holds the project. Nothing SHALL be remembered past the session.

#### Scenario: Asked twice
- **WHEN** the developer answers Yes to the language-server question for a downloaded project and then presses F5
- **THEN** HexIDE asks whether to run its code

#### Scenario: Run allowed first
- **WHEN** the developer allows a downloaded project's code to run before any language-server question, and its load
  refused no member
- **THEN** language servers are told about the project without asking

#### Scenario: Run allowed, with a refused member
- **WHEN** the developer allows a project's code to run, and its load refused a member
- **THEN** the project stays held for language servers until the developer answers their question

#### Scenario: No
- **WHEN** the developer answers No to the language-server question
- **THEN** no server not HexIDE's own is told about the project, and opening another of its documents does not ask again
