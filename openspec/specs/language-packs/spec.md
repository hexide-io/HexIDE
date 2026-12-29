# language-packs Specification

## Purpose
Define what a language pack is and the conventions every one follows, so that adding a language is a
contained piece of work rather than a project.

The localization mechanism is a separate capability; this is the content that rides on it. The bar being set
here is deliberately low in effort and high in consistency — a pack should be one file that anyone who
speaks the language can contribute to, and every pack should behave the same way once it is in.

## Requirements

### Requirement: Public language packs SHALL follow the Windows 11 tiers
In-box languages SHALL follow Windows 11 tier 1 (full language packs). Tier 2 (Language Interface
Packs) SHALL be distributed separately through HexIDE.Localisation. Languages in neither tier SHALL
NOT be carried in the project's public repositories (#2817).

#### Scenario: Moving a tier 2 language out of the box
- **WHEN** Hindi, Persian or Urdu is removed from the shipped set
- **THEN** its pack is removed from HexIDE for separate distribution through HexIDE.Localisation
- **AND** its language and regions are no longer offered by the in-box manifest

#### Scenario: A language in neither Windows tier
- **WHEN** Latin or Esperanto is considered for the public pack set
- **THEN** it is excluded

### Requirement: A language SHALL be one declarative file plus one manifest entry
A pack SHALL be a single data file declaring the language's English display name, its text direction, and its
key-to-string map, and SHALL become available by being listed in the manifest of offered languages, which also holds the
language's own name.

#### Scenario: Adding a language
- **WHEN** a new language is contributed
- **THEN** it consists of one pack file and one manifest entry, with no code change

#### Scenario: Selecting Basque
- **WHEN** a user selects the shipped neutral language `eu` (Basque)
- **THEN** the interface uses the complete left-to-right Euskara translation
- **AND** Latin-script access-key markers and format placeholders are preserved

One file is what makes a translation a contribution rather than a development task: it needs no code, no
build step, and no understanding of the IDE's internals. Requiring a manifest entry rather than discovering
files at startup keeps the offered list explicit and predictable, and avoids scanning behaviour that would
have to be trusted.

### Requirement: A pack SHALL declare only what it translates
A pack that has not been declared in the manifest, and a regional variant of a language already shipped,
SHALL contain only the keys it provides values for, and SHALL NOT be required to enumerate the full key
set.

#### Scenario: A pack covering part of the interface
- **WHEN** an undeclared pack defines values for some keys only
- **THEN** it is valid, and may be completed over time

#### Scenario: A regional variant
- **WHEN** a region pack defines only the keys that differ from its neutral
- **THEN** it is valid and ships, with the remainder resolving through its neutral

Requiring completeness of these would make every new canonical key a breaking change for work in progress,
and would block a contribution until it was finished. Since anything absent resolves to English, a pack
that grows one section at a time is valid at every point along the way.

A **region** is a country or territory variant of a language that already ships — `fr-CA`, `pt-BR`,
`en-GB` — and overriding only what differs from its neutral is the whole of its job: `en-GB` carries
a few dozen keys out of more than a thousand, deliberately. The word is easy to misread as *dialect* or
*minority language*, and that reading is wrong: Basque is not a region of Spanish, it is a language, and it
ships as the neutral pack `eu`. Anything that is a language rather than a variant of one is a neutral,
and the requirement below governs it once declared.

### Requirement: A region SHALL ship a file only if it changes something
A regional variant SHALL be offered through the manifest without requiring a pack file, and SHALL have one
only where it carries genuine overrides.

Most regions of most languages differ in nothing that appears in an IDE. Shipping a file per region anyway
would mean dozens of near-empty files that have to be maintained and reviewed and that say nothing — while
listing the region in the manifest already communicates that it is supported.

#### Scenario: A region with real differences
- **WHEN** a region's usage genuinely differs on some terms
- **THEN** it ships a pack containing exactly those terms

#### Scenario: A region with no differences
- **WHEN** a region differs in nothing
- **THEN** it is offered with no pack file and resolves through its neutral language

### Requirement: Access-key markers SHALL follow the script, not the language
A pack in a Latin-script language SHALL carry one access-key marker per value where the English value has
one, except where the menu collision policy below requires its omission. A Chinese or Japanese pack
(`zh-Hans`, `zh-Hant`, `ja`) SHALL append the English value's access key to the translated text in
parentheses, as `ファイル(_F)`, with that one marker on the Latin letter. A pack in any other non-Latin script
SHALL omit access-key markers entirely.

#### Scenario: Translating into a Latin-script language
- **WHEN** a value's English original carries an access-key marker
- **THEN** the translation carries one, placed on a letter that suits the translated word, unless no
  letter is free under the View and code-context menu collision policy

#### Scenario: Translating into Chinese or Japanese
- **WHEN** a value's English original carries an access-key marker on the letter F
- **THEN** the `zh-Hans`, `zh-Hant` or `ja` translation ends in `(_F)`, and carries no other marker

#### Scenario: Translating into another non-Latin script
- **WHEN** a pack is written in a non-Latin script other than Chinese or Japanese
- **THEN** it carries no access-key markers

Access keys work by showing an underlined Latin letter the user presses. In a script with no such letters
the marker either renders as a stray character or silently does nothing, so carrying one is worse than
omitting it. Chinese and Japanese are the exception because their own Windows convention solves this: the
Latin letter is appended in parentheses, so Alt+F works under native text (#41). Other non-Latin scripts, such
as Arabic and Hebrew, have no such convention and drop access keys, so outside Chinese and Japanese the rule
stays decidable by whoever writes the pack, without a per-language ruling.

### Requirement: IDE access-key markers use underscores
IDE access-key markers SHALL use Avalonia's underscore syntax, never ampersands. Literal ampersands
SHALL be limited to `Str.PropDesc.UseMnemonic`, `Str.Tool.LanguageServers.Title` and
`Str.Tool.ProtocolInspector.NoBody.Unarmed` (#347).

#### Scenario: Greek chrome captions
- **WHEN** the Greek pack supplies language labels or designer and code-editor context captions
- **THEN** the captions contain no ampersand access-key markers, including markers inside words

### Requirement: View and code-context access keys SHALL use a free letter where available
In Latin-script packs, colliding access keys in the View menu and code window's context menu SHALL
be resolved in menu order: the first entry SHALL keep its key, and each later colliding entry SHALL
use the first unused letter of its own label, preferring the start of a word. Keys already unique
SHALL be preserved. Where no unused letter exists, the entry SHALL omit its access-key marker;
an entry SHALL omit its marker only when all letters in its label are already taken (#3121).

#### Scenario: A colliding key with a free letter
- **WHEN** a later entry other than Call Hierarchy shares an earlier entry's key and its label
  contains an unused letter
- **THEN** the later entry uses the first free letter, preferring word starts
- **AND** the earlier entry keeps its key, even if disabled

#### Scenario: No free letter remains
- **WHEN** every letter in a colliding entry's label is already used in its menu
- **THEN** the entry has no access-key marker, rather than a shared key that cannot activate it

This is HexIDE's policy; VB6's own mnemonics have not been measured.

### Requirement: View and code-context collisions in Latin-script packs account for siblings and Call Hierarchy
All sibling entries SHALL count, including disabled entries and submenu headers;
entries inside a submenu belong to that submenu. Call Hierarchy SHALL keep its assigned key, with
clashing siblings yielding to it. No two sibling entries SHALL share a key.

#### Scenario: A sibling collides with Call Hierarchy
- **WHEN** Call Hierarchy shares its assigned key with a sibling entry in the View or code window context menu of a Latin-script pack
- **THEN** Call Hierarchy keeps its assigned key
- **AND** the clashing sibling yields to Call Hierarchy

### Requirement: Document-pane access keys SHALL leave the main menu available
Access keys on controls in the Object Browser, Protocol Inspector, Diagnostics, Language & Debug
Servers and translation editor SHALL be distinct from the main menu bar's access keys in each
shipped pack, including regional overrides. Keys SHALL also be unique among each pane's captions.
Restart in Language & Debug Servers SHALL retain an access key wherever the pack uses access-key
markers, following that pack's script convention (#4040).

#### Scenario: Restart without taking Run's key
- **GIVEN** the English Language & Debug Servers document is active with focus in its content
- **WHEN** the user presses Alt+S
- **THEN** the server's Restart action runs
- **AND** Alt+R remains available to the main menu's Run caption

### Requirement: Chinese SHALL be split by script rather than by region
Chinese SHALL ship as separate Simplified and Traditional packs, and a Chinese-speaking region SHALL resolve
to the pack matching the script it uses.

The difference that matters is the writing system, not the country — a reader of Traditional characters
cannot use a Simplified pack whichever region they select. Treating region as the axis would either produce
several duplicate packs or route readers to the wrong script.

#### Scenario: Selecting a Chinese-speaking region
- **WHEN** a region using Traditional characters is selected
- **THEN** the Traditional pack is used, not a region-specific or Simplified one

### Requirement: Packs SHALL be constrained to translating, not reformatting
A pack SHALL provide text only, and SHALL NOT influence how numbers, dates or currency are parsed or
formatted.

Formatting is the interpreter's concern and is deliberately fixed, because a VB6 program's behaviour depends
on it. Keeping packs to strings means a translator cannot accidentally change what a program computes, and
means translating is a task requiring no knowledge of the runtime at all.

#### Scenario: Translating a pack
- **WHEN** a translator provides values for a language
- **THEN** nothing they can write affects numeric or date handling

### Requirement: Pack coverage SHALL be enforced automatically
The build SHALL fail when a key used by the interface is absent from the canonical pack, and when a pack
defines a key the canonical pack does not.

#### Scenario: Interface text with no canonical value
- **WHEN** interface text references a key the canonical pack does not define
- **THEN** the build fails

#### Scenario: A pack with an unrecognised key
- **WHEN** a pack defines a key that is not canonical
- **THEN** the build fails

The two checks catch opposite mistakes. A key used but not canonical renders as its own raw name, which
reaches a user as gibberish. A key in a pack but not canonical is dead weight — usually a typo, or a
leftover from a renamed key, and it will silently never be used. Both are invisible in review and trivial
for a machine.

### Requirement: The source guard checks literal localization keys
The source guard SHALL check AXAML resource references and literal `Str.*` arguments to C#
`GetString` calls in `IDE/HexIDE`, excluding generated `bin` and `obj` directories. Computed and
interpolated arguments are outside this source guard and require separate coverage at their use sites.

#### Scenario: Localization keys in IDE sources
- **WHEN** the source guard checks `IDE/HexIDE`
- **THEN** it checks AXAML resource references and literal `Str.*` arguments to C# `GetString` calls
- **AND** it excludes generated `bin` and `obj` directories

### Requirement: A declared language SHALL be a complete translation
A pack listed in the manifest of offered languages SHALL define a value for every key in the canonical
pack, and the build SHALL fail when one does not.

#### Scenario: Slovenian is offered
- **WHEN** the user selects Slovenian (`sl`) or its Slovenia region (`sl-SI`)
- **THEN** the complete Slovenian pack supplies the interface text, with Latin-script access-key markers
- **AND** the fileless region inherits the neutral pack
#### Scenario: Estonian is a shipped translation
- **WHEN** the user selects Estonian (`et`) or its Estonia region (`et-EE`)
- **THEN** the IDE uses the complete left-to-right Estonian pack, preserving format placeholders and access-key markers
#### Scenario: Thai is offered as a complete translation
- **WHEN** the user selects Thai (`th`) or its Thailand region (`th-TH`)
- **THEN** the complete Thai pack is used, with left-to-right text and no access-key markers
- **AND** the fileless Thailand region inherits the neutral Thai pack

#### Scenario: A declared language missing a key
- **WHEN** a key exists in the canonical pack and a declared language does not define it
- **THEN** the build fails, naming the language and the missing keys

#### Scenario: Galician as a shipped Windows tier 1 language
- **WHEN** a user selects Galician (`gl`) or its Spain region (`gl-ES`)
- **THEN** the complete Galician pack is used with left-to-right text and Latin-script access keys
- **AND** the build checks its key parity with the canonical English pack (#2774)

Declaring a language is the moment the project tells a user it is available, and the guarantee attached to
that offer is that the interface is in their language rather than partly in English. Nothing else about the
system is worth its cost without it: every pack is a permanent tax on every new key, since one key added to
the canonical pack is one translation owed by each of them, and the only thing that makes the tax worth
paying is that they are all actually complete. It is also the stated reason for refusing further languages,
which is an argument that only holds while it is true.

### Requirement: Absent translations inherit the canonical value
Inheritance SHALL remain the behaviour for a key that is nonetheless absent, so that a gap renders English
rather than a blank control. That is a safety net and SHALL NOT be read as permission to leave the gap: a
missing key is invisible to a reviewer, indistinguishable from a deliberate choice, and reaches a release
unless something fails.

#### Scenario: An absent key reaches the interface
- **WHEN** the interface uses a key that is absent from a declared language's pack
- **THEN** the gap renders English

### Requirement: Translations matching the canonical value are explicit
A value identical to the canonical one SHALL still be stated explicitly.

#### Scenario: A key whose translation is the English word
- **WHEN** the correct value in a declared language is identical to the canonical one
- **THEN** it is stated explicitly rather than inherited

This is not duplication: an explicit entry records a decision — that a product term stays as it is, or that
the word is already correct in this language — and distinguishes it from a key nobody has examined.
Omission collapses those two into one, which is exactly the drift this requirement exists to prevent.

### Requirement: The declared set and the pack directory agree
Completeness SHALL be measured against the declared set rather than against the directory, and the two
SHALL agree in both directions.

#### Scenario: A declared language with no pack file
- **WHEN** the manifest offers a language for which no pack exists
- **THEN** the build fails

#### Scenario: An undeclared full translation
- **WHEN** a pack file is a full translation and the manifest does not list it
- **THEN** the build fails, because whether it ships is a decision rather than an accident

A declared language with no pack silently renders wholly in English while
appearing in the menu; an undeclared full translation on disk is kept current by every translation pass
without anyone having decided it ships, which is how two of them came to be complete before that decision
was taken.

### Requirement: Test packs SHALL stay out of the product assembly
Synthetic localisation fixtures SHALL belong to the test project and SHALL NOT be embedded in the product
assembly in either Debug or Release builds.

#### Scenario: Building the IDE
- **WHEN** the IDE is built in Debug or Release
- **THEN** neither `zz.json` nor `zz-ZZ.json` is present among its localisation assets
- **AND** the test project can still exercise region-over-neutral-over-canonical inheritance
