## MODIFIED Requirements

### Requirement: Closed manifest vocabulary

Project types SHALL use the eight approved ids and retain order, with duplicates refused. Menu
visibility SHALL accept only `project.references` and `tools.references`; toolbar visibility SHALL
accept only `standard`, `edit`, `debug` and `form-editor`. Language overrides SHALL name a shipped
language or a region in the shipped language manifest. Visibility values SHALL be JSON booleans.
Duplicate map entries SHALL be refused.

The optional `suites` member SHALL be an array of at most 8 objects, each with exactly the members
`package`, `version` and `manifest`. `package` MUST follow the package id grammar, and `version` MUST be
an exact semantic version: ranges, wildcards and floating names SHALL be refused. `manifest` SHALL be a
portable file reference to a folder inside the bundle. Two entries MUST NOT name the same package or the
same folder.

#### Scenario: Unknown surface

- **WHEN** a declaration uses a menu or toolbar id outside the published catalogue
- **THEN** validation refuses the declaration

#### Scenario: A suite named by a version range

- **WHEN** a `suites` entry gives a version range or a floating name instead of an exact version
- **THEN** validation refuses the declaration, attributing the entry's `version` field

#### Scenario: Two entries name one suite

- **WHEN** two `suites` entries name the same package
- **THEN** validation refuses the declaration as a duplicate

### Requirement: Detached bundle assembly

The standalone assembler SHALL read the manifest and every declared payload through the contained
reader before returning an immutable map of detached JSON objects. It SHALL NOT apply captured data
to IDE services.

For each `suites` entry, the assembler SHALL read through the contained reader exactly the six
signing-envelope files the package format defines, from the entry's folder, and SHALL capture their
bytes uninterpreted. The assembler SHALL read those six files by name, SHALL NOT enumerate the folder,
and SHALL NOT read any other file in it. A missing envelope file SHALL refuse the bundle with the
folder and file attributed. The assembler SHALL NOT verify signatures or decide trust: that belongs to
the package trust checks, which run when the suite is offered.

#### Scenario: Payload changes after assembly

- **WHEN** a referenced file changes after assembly returns
- **THEN** the captured JSON retains its original values

#### Scenario: A suite folder is incomplete

- **WHEN** a `suites` entry's folder lacks one of the six envelope files
- **THEN** assembly refuses the bundle with the folder and the missing file attributed

#### Scenario: Envelope bytes change after assembly

- **WHEN** an envelope file changes on disk after assembly returns
- **THEN** the captured bytes, which are what the trust checks later verify, are unchanged
