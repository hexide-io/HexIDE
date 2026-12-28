# profiles Specification

## Purpose

Provide session profiles selected from validated bundles, including settings-default, theme, keymap,
language, References visibility and New Project offerings (#504). Profiles replace the personality APIs.
Bundle containment and byte capture use the shared [profile catalog](../profile-catalog/spec.md).
The surface renderers remain subsequent deliveries in
`openspec/changes/2026-10-25-profiles-supersede-personalities/`.

## Requirements

### Requirement: Bundle loading produces an immutable snapshot
The profile loader SHALL validate a version-1 `profile.json` and read all referenced JSON into an
immutable snapshot before returning it. It SHALL preserve omitted surfaces and distinguish omitted
project types from an explicitly empty array. It SHALL accept only the approved manifest members,
project type ids, currently published visibility ids and settings-default allowlist. Existing pack
wire formats SHALL be reused; pack semantic warning rules remain with their adapters.

#### Scenario: A later payload fails
- **WHEN** a bundle has valid visibility entries but a missing or malformed referenced payload
- **THEN** loading fails with source and file attribution, without applying any surface or changing an
  earlier snapshot
- **AND** the error can be formatted through the localization service with a bundle-checking remedy

### Requirement: Resolution has deterministic sources
The loader SHALL classify `none`, paths and names in that order. Omission SHALL select indexed embedded
`neutral`; `neutral`, `vb6`, `vbaode` and `vba` SHALL be reserved embedded names. Other names SHALL
resolve only under the supplied user-data directory's `profiles/<id>` directory, whose manifest id MUST match. Explicit
paths SHALL resolve against the supplied invocation directory and retain absolute-path provenance.

#### Scenario: An installed bundle collides with a built-in
- **WHEN** the installed profiles directory contains `vb6`
- **THEN** name selection returns embedded `vb6` and explicit path selection returns the disk bundle

### Requirement: Referenced files stay inside the bundle
The loader MUST reject rooted references, drive-relative references, traversal and links inside bundles
on every host, including Windows path spellings on Unix. It MUST read bundles without writing them.

#### Scenario: A payload traverses an intermediate symlink
- **WHEN** a referenced file or its ancestor inside the bundle is a symbolic link
- **THEN** loading is refused with the source and referenced filename identified

### Requirement: Profiles can supply the server settings an add-in names
The allowlist SHALL include `languageServerSettings`, an object keyed by server id whose values are
JSON objects. From it, a contributed server SHALL get only the values at the JSON Pointers its add-in names, never an object,
alone or in a list. The IDE SHALL build the server's settings from those values.

#### Scenario: A profile sets more than the add-in names
- **WHEN** a profile holds a setting the server's add-in names and one it doesn't
- **THEN** the server gets the first over the add-in's own settings, and the log names the second without its value

#### Scenario: An add-in names no settings
- **WHEN** a profile holds settings for a server whose add-in names none
- **THEN** the server gets the add-in's own settings, unchanged

#### Scenario: A profile's settings hold text that can't be read
- **WHEN** a profile's settings for a server hold half of a surrogate pair
- **THEN** none of them is used, and the log and the Language & Debug Servers window say so

#### Scenario: An add-in stores the settings it read
- **WHEN** an add-in reads its server's settings, changes one and stores them
- **THEN** nothing the profile was refused is among the user's settings

### Requirement: The user's own server settings take the place of a profile's
The user's own settings for a contributed server SHALL be used whole, with nothing from the profile added. Unedited defaults
SHALL NOT be persisted.

#### Scenario: The user has settings of their own
- **WHEN** the user has set the server's settings in the IDE, or written them for it in `lsp-servers.json`
- **THEN** nothing in the profile's settings for that server is used

#### Scenario: A user's server override is removed
- **WHEN** a user removes their object for a server with a profile default
- **THEN** that server resolves the add-in's own settings with the profile's values for those it names
- **AND** overrides for other server ids and the profile's files remain untouched

### Requirement: Profiles can name a default F5 runner
A manifest MAY specify `defaultRunner` as an add-in launch key in the form `<add-in id>/<title>`.
The first slash ends the id, in which a slash is written `%2F` and a percent sign `%25`. The title is written as it is.
The loader SHALL refuse a non-string value with `InvalidType` and a key without non-blank text on
both sides of the first slash with `InvalidValue`. A valid key SHALL be retained in the session's profile
snapshot even when the launch is unavailable. Built-in profiles SHALL omit this member.

#### Scenario: A bundle names a launch that is not installed
- **WHEN** the manifest names a well-formed launch key for an unavailable launch
- **THEN** the profile loads with the key available for F5 selection

#### Scenario: A bundle contains an invalid runner key
- **WHEN** `defaultRunner` has the wrong type or does not have the launch key form
- **THEN** startup is refused with the profile and manifest file identified

### Requirement: Every setting has an explicit profile-default policy
The profile loader SHALL accept only the approved `settingsDefaults` members with their validated
types and editor limits. It SHALL refuse excluded or unknown settings with `DisallowedSetting` and
invalid allowed values with `InvalidType`. Every settable `ISettingsService` property MUST be allowed
or explicitly excluded with a reason next to the loader's allowlist.

#### Scenario: Approved starting settings
- **WHEN** a profile supplies starting settings
- **THEN** it may set only the following members with the specified types and limits:

- the integers `tabWidth`, `gridWidth` and `gridHeight`;
- the names `activeTheme`, `activeKeymap` and `activeLanguage`, and the non-blank string `editorFontFamily`;
- `activeLook`, the id of the look the IDE starts with, or empty for none, which selects nothing unless something trusted offers it;
- the number `editorFontSize` (6–72) and the integer `stickyScrollDepth` (1–10), matching Options;
- `true` or `false` for `requireVariableDeclaration`, `autoListMembers`, `listMembersAsYouType`, `autoQuickInfo`, `autoIndent`,
  `formatOnSave`, `showGrid`, `alignToGrid`, `promptForProjectOnStartup`, `isStandardToolbarVisible`,
  `isEditToolbarVisible`, `isDebugToolbarVisible`, `isFormEditorToolbarVisible`, `isMinimapVisible`,
  `showInlayHints`, `showCodeLenses`, `showQuickFixBulb`, `colorBracketsByDepth`, `showIndentGuides` and `isStickyScrollEnabled`;
- `languageServerSettings`, an object keyed by server id whose values are JSON objects.

#### Scenario: Settings reserved for user choices or other payloads
- **WHEN** a profile supplies any of the following settings
- **THEN** loading fails with `DisallowedSetting` for the given reason:

- `loadUnsignedAddins`: security; profiles must not weaken add-in signature checks.
- `revocationListUrl`: security; profiles must not redirect or disable revocation updates.
- `errorTrapping`: the user's debugger halt policy, not a profile's runtime default (#1070).
- `reloadFilesChangedOutsideIde`: replacing open documents with disk changes stays the user's choice (#2504).
- `editorColorOverrides`: per-theme user edits; profiles supply colours through their theme payload.
- `serverChatTools`: the user's consent for each server's AI Chat tools, never a profile's decision.
- `window`: the user's window position, size and state, not a portable starting setting.
- `startAutomation`: security; only the user turns on automation at startup, never a profile (#6844).
- `printedDocumentsFolder`: security; a path on this machine. A profile, which may come from anyone, must not
  choose where a program's output is written (#7107).

#### Scenario: A new setting is added
- **WHEN** a settable property is added to `ISettingsService`
- **THEN** a reflection test maps it to the JSON name used by settings persistence
- **AND** the test fails naming the property unless it is allowed or explicitly excluded with a reason
- **AND** the failure explains that it must join the profile list or the exclusion list with a reason

### Requirement: Settings defaults preserve explicit user choices
The settings reader SHALL accept defaults from a validated profile snapshot, layering host defaults,
explicitly present profile defaults and explicitly present saved user properties in that order. It
SHALL apply existing settings value validation and SHALL NOT persist unedited profile defaults.
Startup SHALL supply the selected snapshot to the settings reader.

#### Scenario: A saved value equals the host default
- **WHEN** a profile supplies a different value and the saved settings file explicitly holds the host default
- **THEN** the saved value wins
- **AND** omitted saved properties retain their profile defaults

#### Scenario: An unrelated setting is saved
- **WHEN** a user changes one setting after loading profile defaults
- **THEN** only edited settings are written, preserving saved properties without copying unedited profile values

### Requirement: Profile themes preserve saved choices and apply atomically
The theme adapter SHALL consume the snapshot's existing theme-pack format without reopening its file.
A theme payload SHALL supersede a profile settings theme default; an explicitly saved user theme
choice SHALL supersede the payload, including a choice equal to the host default. Known invalid
colours MUST reject the bundle before any surface is applied. Unknown colour keys SHALL retain the
existing warn-and-skip behaviour, with bundle and file attribution. The adapter SHALL prepare its
resource dictionary before replacing the active override and SHALL select a deterministic Light or
Dark variant. Startup SHALL supply the selected snapshot to this adapter.
A theme payload MUST have a non-blank `name`. Reading and checking a profile SHALL NOT create anything
that belongs to the UI thread, because the profile is read before that thread starts (#8818).

#### Scenario: A profile that brings a theme is selected at startup
- **WHEN** HexIDE starts with a valid profile that brings a theme
- **THEN** its window opens with that theme applied

#### Scenario: A theme payload has no name
- **WHEN** a theme payload has no `name`, or a blank one
- **THEN** the loader refuses the bundle with source and file attribution

#### Scenario: A profile has a theme payload and a saved Classic choice
- **WHEN** the saved settings explicitly select Classic
- **THEN** Classic is applied instead of the profile theme
- **AND** an omitted saved theme choice would allow the profile payload to override the profile default

#### Scenario: A known colour is invalid
- **WHEN** a theme payload contains a valid colour followed by an invalid known colour
- **THEN** the loader refuses the bundle with source and file attribution
- **AND** the active theme and resource dictionaries remain unchanged

### Requirement: Profile keymaps preserve explicit choices and validate before application
The keymap adapter SHALL consume the snapshot's existing keymap-pack format without reopening its
file. Its payload SHALL supersede a profile settings keymap default; explicit saved or edited user
choices SHALL supersede the payload, including Default, and saving SHALL preserve that provenance.
Omitted command bindings SHALL retain baseline gestures; empty bindings SHALL clear them. Invalid
known gestures MUST reject the bundle before application. Unknown commands SHALL retain warn-and-skip
behaviour with bundle and file attribution. Startup SHALL supply the selected snapshot to this adapter.

#### Scenario: A payload is selected without an explicit user choice
- **WHEN** the profile supplies a keymap payload and a different settings default
- **THEN** the snapshot payload is applied without persisting it as a user choice
- **AND** a subsequent explicit Default choice restores baseline gestures, including after saving

#### Scenario: A known gesture is invalid
- **WHEN** a payload contains a valid binding followed by an invalid known gesture
- **THEN** loading fails with bundle and file attribution
- **AND** the current command gestures remain unchanged

### Requirement: Profile language overrides retain fallback and user precedence
The language adapter SHALL read language-override strings from the validated snapshot without reopening
bundle files. It SHALL merge profile neutral and region strings above shipped strings using the existing
locale chain, including Chinese script neutrals, and SHALL retain user neutral and region overrides as
the final tiers. It SHALL reuse user-translation orphan-key, blank-value and placeholder validation,
skipping invalid entries. It MUST NOT extend the selectable locale inventory or persist profile strings
as user translations. Startup SHALL supply the selected snapshot to this adapter.

#### Scenario: A profile supplies neutral and regional translations
- **WHEN** a region is selected with profile overrides for both it and its neutral language
- **THEN** regional profile strings override neutral profile strings and missing entries retain shipped fallback
- **AND** English profile strings affect only the English locale chain

#### Scenario: A user clears a translation override
- **WHEN** a user override that supersedes a profile string is cleared
- **THEN** the active language is reapplied and reveals the profile string without writing it to user storage

#### Scenario: A profile translation breaks placeholders
- **WHEN** a profile entry omits a canonical placeholder or contains malformed format braces
- **THEN** that entry is skipped while other valid entries still apply

#### Scenario: A profile translation gives a placeholder a width or a format
- **WHEN** a profile entry gives a placeholder a width or a format that the canonical English doesn't
- **THEN** that entry is skipped

### Requirement: Startup selects one profile before constructing consumers
The desktop CLI SHALL accept one `--profile <value>` or `/profile <value>` selector in Debug and Release.
It SHALL resolve against the invocation directory and the fully parsed user-data directory, independent
of flag order. Omission SHALL select embedded `neutral`; `none` SHALL select a null snapshot with baseline
offerings. A selected
bundle MUST validate before application, and rejection MUST exit with code 2 and an attributed localized
remedy rather than silently selecting a different bundle. Selection SHALL NOT be persisted.

#### Scenario: User-data flag follows the selector
- **WHEN** an installed profile name precedes the user-data flag
- **THEN** lookup still uses that user-data directory's profiles folder

### Requirement: Removed flags explain the replacement
The CLI MUST remove `--personality` and `/personality` from accepted options and help. Either spelling
SHALL refuse startup with exit code 2 and a localized diagnostic naming `--profile vb6`, `--profile vbaode`
and `--profile vba`, even alongside a valid profile selector. Missing or repeated profile selectors SHALL
also refuse startup with an actionable localized message. Help-only requests SHALL succeed before
validation. The rendered replacement help row MUST fit the 94-column budget.

#### Scenario: A stale launch script
- **WHEN** the command line includes the removed personality flag and a valid profile selector
- **THEN** the IDE explains the replacement without opening a window

### Requirement: Built-ins preserve migration offerings
The profile service SHALL use ordered stable template ids and References visibility from the selected
snapshot, retaining host defaults for omitted entries and preserving an explicitly empty project list.
Built-in `neutral` SHALL name no templates or visibility overrides, offering every registered template
in registration order and the host's References defaults. Built-in `vb6` SHALL show Project References
and offer all eight baseline templates in order; `vbaode` SHALL show Tools References and offer only Standard EXE; `vba` SHALL show Tools References and offer none.
The opposite References placement SHALL be hidden. Built-ins SHALL supply no theme, keymap, translation,
settings or toolbar overrides. Profiles SHALL NOT change runtime functionality.

#### Scenario: Reduced built-in
- **WHEN** the selected bundle is `vba`
- **THEN** New Project has no built-in templates and Tools References remains visible
- **AND** opening and running an existing project uses the same underlying implementation

### Requirement: None is the recovery selection
`--profile none` SHALL load no bundle, discovered user packs, user translations, saved settings/layout
or add-ins. It SHALL use the host baseline, Default keymap, Classic theme and neutral English.
Configuration changes SHALL stay in memory and MUST NOT rewrite or delete saved settings/layout or
translation overrides. Safe mode SHALL retain explicit project-opening arguments and new-project
flags and SHALL NOT claim to sandbox language servers.

#### Scenario: Recovering from a broken customization
- **WHEN** the user launches with `--profile none`
- **THEN** customization inputs are bypassed and the saved configuration remains intact
- **AND** layout reset and automatic saves change only this session's state

#### Scenario: Persistent recovery notice
- **WHEN** the user launches with `--profile none`
- **THEN** the window title SHALL identify the recovery session and state that settings changes will not be saved
- **AND** the localized notice SHALL remain through project selection, run/break/design state changes and language changes
- **AND** launches with other profile selections SHALL omit the recovery notice

#### Scenario: Language confirmation during recovery
- **WHEN** a recovery session changes the IDE language
- **THEN** the confirmation gate and automation reply use a localized notice that the change lasts only this session
- **AND** the reply does not promise saving for later starts

#### Scenario: Opening a project during recovery
- **WHEN** a recovery launch names an explicit project path
- **THEN** the startup hook still opens that project

### Requirement: Project surfaces share profile offerings
New Project and the toolbar Add Project flyout SHALL read the same ordered built-in template offerings
from the profile service. The flyout SHALL disable unsupported templates. With no offerings, each
surface SHALL show a localized explanation directing the user to open an existing project, and the
dialog SHALL keep its New action disabled. Existing and Recent project opening SHALL remain available.
Add-in templates SHALL retain their existing separate contribution to the New Project dialog.
The IDE SHALL offer VB6's built-in templates only while VB6's project type is registered, including
when a startup hook requests a default project.
The empty-state explanation SHALL distinguish no registered first-party or add-in templates from
registered templates excluded by the profile.

#### Scenario: No project templates installed
- **WHEN** no registered first-party project type or add-in offers a template
- **THEN** the New tab and the New Project flyout explain that no installed project type makes new projects
- **AND** they direct the user to open an existing project

#### Scenario: Default project unavailable
- **WHEN** a startup hook requests a default project and no registered first-party project type offers Standard EXE
- **THEN** the IDE shows a localized message naming the distribution and creates no project
- **AND** both saved and unsaved default-project launch modes leave the IDE running with the existing workspace unchanged
- **AND** an empty workspace remains empty; a restored group retains its name, project order, startup project and saved path
- **AND** Save Project, Save Project As, Make, Start, Add Form, Add Module, Add Class Module and Project Properties are disabled

#### Scenario: Reduced profile on both surfaces
- **WHEN** the selected profile is `vba`
- **THEN** neither surface offers a built-in template and both explain how to continue

#### Scenario: Full and intermediate profiles
- **WHEN** VB6's project type is registered and the selected profile is `neutral` (including omission), `vb6` or `vbaode`
- **THEN** both surfaces offer respectively eight templates or Standard EXE only, in profile order
- **AND** the flyout cannot invoke unsupported template entries
