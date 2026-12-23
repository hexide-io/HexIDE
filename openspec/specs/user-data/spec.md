# user-data Specification

## Purpose
Where HexIDE keeps what belongs to one user rather than to a project — settings, window layout, recent
projects, language server configuration, add-in consent and revocations, translations — and how a session is
pointed somewhere else. The contract is that one session has exactly one such directory, because every way of
getting that wrong fails silently: a setting that does not persist, consent asked twice, a revocation that is
never found.

## Requirements

### Requirement: Per-user files SHALL live in one directory
Every file HexIDE keeps for a user — settings, window layout, recent projects, language server
configuration, add-in consent and revocations, user translations — SHALL be read from and written to a
single per-user directory, and that directory SHALL be an absolute path.

Logs are not per-user files for this purpose.

#### Scenario: A file is always found where it was written
- **WHEN** a setting is written and later read in the same session
- **THEN** both use the same absolute directory, whatever the working directory is

### Requirement: The default per-user directory requires an absolute location
By default it is `%AppData%\HexIDE` on Windows, `$XDG_CONFIG_HOME/HexIDE` on Linux and macOS where
`XDG_CONFIG_HOME` is set, and `~/.config/HexIDE` otherwise. Where no absolute location can be determined, the
IDE SHALL fail rather than fall back to a relative path, because every consequence of a relative one is
silent: settings not persisting, consent asked again, a revocation not found.

#### Scenario: No absolute location for the default directory
- **WHEN** no absolute location can be determined
- **THEN** the IDE SHALL fail rather than fall back to a relative path

### Requirement: A session SHALL be able to keep its per-user files elsewhere
When HexIDE is started with `--user-data-dir <path>`, every per-user file for that session SHALL be read from
and written to that directory instead of the default, and the default directory SHALL be neither read nor
written.

The redirect SHALL apply for the whole session or not at all. A session SHALL NOT read some per-user files
from one directory and others from another.

#### Scenario: A demo runs on its own configuration
- **WHEN** HexIDE is started with `--user-data-dir` naming a directory that holds its own `lsp-servers.json`
- **THEN** the language servers configured there are the ones started
- **AND** nothing in the default per-user directory changes

### Requirement: A new per-user directory is created on first use
A directory that does not exist SHALL be created on first use, so a new one behaves as a first install.

#### Scenario: A new directory starts from defaults
- **WHEN** HexIDE is started with `--user-data-dir` naming a directory that does not exist
- **THEN** the directory is created and the session starts with default settings

### Requirement: A pack that is a link SHALL NOT be opened
A theme, keymap or translation file in the per-user directory that is a link SHALL NOT be followed, listed or opened, as in a
profile bundle, and the log SHALL name it. It SHALL be checked when the folder is listed and again when a theme or keymap is
opened. The folder that holds them MAY be a link.

#### Scenario: An unpacked theme that is a link
- **WHEN** a pack someone else made is unpacked into the themes folder with a link in it that names another computer
- **THEN** that computer isn't contacted, the theme isn't offered, and the log says why

### Requirement: Redirecting the per-user directory preserves the add-in installation location
Add-ins SHALL still load from beside the executable, which is where they are installed; only the record of
which ones the user allowed or blocked moves with the directory.

#### Scenario: Loading add-ins with a redirected directory
- **WHEN** HexIDE is started with `--user-data-dir <path>`
- **THEN** add-ins SHALL still load from beside the executable
- **AND** only the record of which ones the user allowed or blocked moves with the directory

### Requirement: A malformed user data option SHALL stop the IDE starting
When `--user-data-dir` is given with no directory after it, or with another option where the directory
should be, HexIDE SHALL NOT start. It SHALL state why and exit with a non-zero status.

An argument HexIDE does not recognise is skipped and the IDE starts normally. A malformed `--user-data-dir` is not,
because the option is given to keep a session away from the user's real settings, and starting normally would run the session
on exactly those.

#### Scenario: The directory is missing
- **WHEN** HexIDE is started with `--user-data-dir` as its last argument
- **THEN** it prints that the option needs a directory and exits with status 2
- **AND** no window opens and no per-user file is read or written

#### Scenario: Another option is where the directory should be
- **WHEN** HexIDE is started with `--user-data-dir --newproject`
- **THEN** it exits with status 2 rather than creating a directory named `--newproject`

### Requirement: Settings saves SHALL preserve changes made outside the instance
A settings save SHALL re-read `settings.json`, apply only properties changed by this instance since its
last load or successful save, and replace the file atomically with `AtomicFileWriter`. Loading SHALL NOT
mark properties as changed. A save with no changes SHALL leave the file untouched. Unknown fields SHALL
be preserved. A failed save SHALL retain pending changes for a later retry.

#### Scenario: Another instance changes a setting
- **WHEN** one instance saves a setting and an instance with an older snapshot saves its window state
- **THEN** both the setting and the new window state survive

#### Scenario: A hand edit enables revocation retrieval
- **WHEN** `revocationListUrl` is edited on disk while the IDE is running and the IDE saves another property
- **THEN** the edited URL survives, including after subsequent saves
