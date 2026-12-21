## ADDED Requirements

### Requirement: A project SHALL be held while its code or its refusals are unanswered
HexIDE SHALL hold a project while any file of its code came from outside this computer and has not been allowed, or
while its project file, or its group's file, names a member that its load refused. A refused member SHALL be named as
the project's file wrote it, and nothing SHALL be read from where it points to decide whether to hold the project.

#### Scenario: One downloaded module
- **WHEN** a project of which `Module1.bas` is marked as downloaded is opened
- **THEN** the project is held

#### Scenario: A member the load refused
- **WHEN** a project file names a module on another computer, and its load refused that module
- **THEN** the project is held, and nothing is read from that computer

### Requirement: A language server not HexIDE's own SHALL NOT start for, or be told about, a held project
While a project is held, a language server not HexIDE's own SHALL NOT start for it, and nothing its registration runs
before launch SHALL run for it. The server SHALL NOT be told about the project's documents, its folders or any folder
holding or inside one, the files watched for it, or the project a workspace artefact is made or imported for, and its
process SHALL NOT start in the project's folder.

#### Scenario: Another VB6 server attached
- **WHEN** a held project's module opens, and an attached server claims `.bas`
- **THEN** that server is neither started nor sent the module until the developer allows it

#### Scenario: A server already running for another project
- **WHEN** a held project's module opens while an attached server runs for another project
- **THEN** the server is sent nothing about the module, and is told no folder of the held project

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
When a document of a held project opens and a server not HexIDE's own claims it, HexIDE SHALL ask whether to start it,
naming the servers, the project and each file that holds it, with No as the default button. Servers and documents that
wait together SHALL share one question. While another code-trust question is up, HexIDE SHALL NOT ask, and the server
SHALL wait without that counting as a No. A waiting server SHALL say so in the Language Servers window.

#### Scenario: Two servers claim the document
- **WHEN** two attached servers claim a held project's module as it opens
- **THEN** HexIDE asks one question, naming both

#### Scenario: The run question is up
- **WHEN** a held project's module opens while HexIDE is asking whether to run its code
- **THEN** HexIDE asks nothing more, and the server waits

#### Scenario: Waiting is shown
- **WHEN** a server is held for a project before it has started
- **THEN** the Language Servers window says it is waiting for the project's code-trust answer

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
