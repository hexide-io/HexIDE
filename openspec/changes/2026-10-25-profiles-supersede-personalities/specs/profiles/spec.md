## Purpose

Define a data-only base-experience bundle selected by name, directory or none. Profiles subsume the
retired personality concept without changing project compatibility or interpreter semantics.

## ADDED Requirements

### Requirement: A profile carries declarative data only
A profile MUST NOT supply code, markup, new localization keys or executable callbacks.

#### Scenario: A manifest names something executable
- **WHEN** a profile manifest declares an assembly, AXAML, a script or an executable hook
- **THEN** validation refuses the declaration without returning a snapshot

### Requirement: A profile can set menu and toolbar visibility by host-owned id
A profile MAY set visibility through Boolean maps keyed by host-owned ids. `menuVisibility` SHALL
key entries by published menu placement id. `toolbarVisibility` SHALL key entries by band id or published
`band.command-id` button placement id. The IDE SHALL apply each map to the named entries, preserve
baseline visibility for omitted entries, and hide descendants when a menu parent is hidden.

#### Scenario: A profile hides a menu parent
- **WHEN** `menuVisibility` sets a published menu parent placement to `false`
- **THEN** the parent and its descendants are hidden
- **AND** unrelated menu placements omitted from the map retain baseline visibility

#### Scenario: A profile hides a toolbar band
- **WHEN** `toolbarVisibility` sets the `standard` band to `false`
- **THEN** that band is hidden and omitted bands retain baseline visibility

#### Scenario: The same command appears on more than one toolbar
- **WHEN** `toolbarVisibility` sets one published `band.command-id` button placement to `false`
- **THEN** that button is hidden and omitted placements of the same command retain baseline visibility

### Requirement: Profile defaults preserve explicit user choices
Configuration SHALL layer host defaults, profile defaults/payloads, explicit saved user values, then
session flags. Defaults SHALL use the design's settings allowlist. Profile payloads SHALL override
profile settings selections. User translations SHALL override profile translations at each locale
fallback layer. Saved visibility SHALL NOT reverse profile exclusions.

#### Scenario: Saved choice differs from the profile
- **WHEN** a user explicitly saved a theme selection and the selected profile supplies a theme
- **THEN** the saved selection wins without modifying the bundle
