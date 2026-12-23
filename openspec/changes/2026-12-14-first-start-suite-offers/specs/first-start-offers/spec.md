## Purpose

Offer the provider suites that the selected profile names, at first start and without blocking the IDE. Every suite
is shown in exactly one state, and nothing is downloaded, granted or launched until the person accepts a disclosed
offer (#2904). Installation, signatures, consent identity and acquisition are the package format's; this capability
is the offer that uses them. The design is in `openspec/changes/2026-12-14-first-start-suite-offers/`.

## ADDED Requirements

### Requirement: The offer is non-blocking and downloads nothing by itself

When the selected profile names a suite that is not active, the IDE SHALL show a non-blocking bar in the main window
naming each such suite and its state. The IDE MUST stay usable while the bar is shown. The bar SHALL offer Review,
Not now and Don't ask again for this version, and SHALL NOT download, grant or launch anything itself. Review SHALL
open the package consent dialog, and only accepting there SHALL start an acquisition.

#### Scenario: First start under a profile that names a missing suite

- **WHEN** the IDE starts under a profile naming a suite version that is not installed
- **THEN** the bar names the suite as missing, and no byte of it has been downloaded
- **AND** the IDE's menus and editors work while the bar is shown

#### Scenario: Not now

- **WHEN** the person chooses Not now
- **THEN** the bar closes, nothing is downloaded, and the next start offers the suite again

### Requirement: Each named suite is in exactly one reported state

Before anything is fetched or launched, each suite the profile names SHALL resolve to exactly one of: active,
awaiting consent, missing, older version in use, newer version in use, not available on this platform, needs a
runtime, refused, unavailable offline, or declined for this version. The IDE MUST NOT use another version in place
of the named one without showing it.

#### Scenario: No artifact for this platform

- **WHEN** the suite's signed manifest has no artifact for this platform
- **THEN** the bar says the suite is not available on this platform and offers no install

### Requirement: An offer never changes versions silently

An offer SHALL name the exact version the profile names. It SHALL NOT downgrade an installed newer version, and an
installed build of the named version whose manifest hash differs from the profile's SHALL be refused.

#### Scenario: An older version is installed

- **WHEN** the profile names a version higher than the one installed and active
- **THEN** the bar offers the named version and says that the installed version stays in use until then

#### Scenario: A newer version is installed

- **WHEN** a higher version than the named one is installed and active
- **THEN** the IDE shows a one-line notice, offers nothing, and keeps the installed version

### Requirement: A suite's trust failure refuses the suite, not the profile

A suite whose embedded manifest fails the package trust checks (signature, chain, revocation, publisher namespace,
package id or compatibility) SHALL be shown as refused with its reason, and SHALL NOT be offered for install. It
SHALL be named by the package id the profile gives, and no text from the unverified manifest SHALL be shown. The
profile's other surfaces SHALL still apply. A profile whose `suites` member is malformed SHALL be refused as any
malformed profile is.

#### Scenario: A named suite's publisher has been revoked

- **WHEN** the profile names a suite whose publisher appears on the revocation list
- **THEN** the bar shows that suite as refused, naming the revocation, with no install offered
- **AND** the profile's theme, keymap and other surfaces still apply

### Requirement: A download's first grant needs a fresh revocation list

After the person accepts a download offer, and before anything is downloaded, the IDE SHALL fetch the revocation
list afresh, whether or not any package is already installed. If the fetch fails, the IDE MUST NOT download or grant
anything, SHALL say that revocation status could not be checked, and SHALL offer to retry. If the user's settings
give the list no address, the IDE MUST NOT download or grant anything, and SHALL say why.

#### Scenario: The revocation list cannot be fetched before a download

- **WHEN** the person accepts a download offer and the revocation list cannot be fetched
- **THEN** nothing is downloaded or granted, and the dialog offers Retry

#### Scenario: The fresh list revokes the build

- **WHEN** the fetch succeeds and the newest verified list revokes the build the person accepted
- **THEN** nothing is downloaded or granted, the dialog says the build is revoked, and the suite is refused

#### Scenario: The fetch finds the list already held

- **WHEN** the fetch reaches the list and it is the one already held
- **THEN** the check counts as made, and the build is checked against the held list

#### Scenario: The fetch finds an older list

- **WHEN** the fetch returns a validly signed list issued before the list already held
- **THEN** the check counts as failed, as if the list couldn't be fetched

#### Scenario: The person cancels the check

- **WHEN** the person presses Cancel while the revocation list is being fetched
- **THEN** nothing is downloaded or granted, the pending-activation record is cleared, and the offer remains

#### Scenario: Revocation checking is turned off

- **WHEN** the user's settings leave the revocation list's address blank and the person accepts a download offer
- **THEN** nothing is downloaded or granted, and the dialog says revocation checking is turned off

### Requirement: Revocation lists are verified and never roll back

Every revocation list the offer uses, whether fetched, cached or bundled, SHALL be verified against the root before
use, and a list that fails verification SHALL count as no list. A fetched list whose issue date is not newer than
the newest verified list already held, the bundled list included, SHALL be refused, and the held list SHALL stay in
use.

#### Scenario: An older signed list is served

- **WHEN** the fetch returns a validly signed list issued before the list already held
- **THEN** the held list stays in use, and a build it revokes stays refused

#### Scenario: The cached list fails verification during an offline install

- **WHEN** a local-file install runs offline and the cached list fails verification
- **THEN** the build is checked against the next-newest list that verifies, and that list's issue date is shown

### Requirement: A local file's first grant states the list it was checked against

For an install from a local file, the IDE SHALL attempt a fresh fetch of the revocation list. If that fails, it
SHALL check the build against the newest list it holds, SHALL show that list's issue date before the grant, and SHALL
apply later lists to the grant as they arrive.

#### Scenario: Offline install from a file

- **WHEN** the person installs a suite from a local file with no network
- **THEN** the build is checked against the newest held list, and the dialog shows that list's issue date
- **AND** a later list that revokes the build refuses it at the next refresh

### Requirement: Answers are remembered per version and manifest

Don't ask again for this version SHALL be stored per user, keyed by package id, version and manifest hash. A changed
version or manifest hash SHALL ask again. Not now SHALL NOT be stored. A declined suite SHALL remain installable
from Options.

#### Scenario: The profile's pin moves

- **WHEN** the person declined a suite's version, and a later profile names a newer version of it
- **THEN** the bar offers the newer version

### Requirement: Recovery and offline starts make no offer

A recovery start (`--profile none`) SHALL make no offer and SHALL activate no suite that a profile names. When the
network is unreachable and the archive is not cached, the suite SHALL be reported as unavailable offline in a one-line
notice, without a bar, and installation from a local file SHALL remain available. Before the person accepts an
offer, the IDE MUST NOT contact any host: whether it is offline SHALL come only from the operating system's report.

#### Scenario: Recovery start

- **WHEN** the IDE starts with `--profile none`
- **THEN** no suite offer is shown and no suite is activated from a profile

#### Scenario: Offline first start

- **WHEN** the selected profile names a missing suite and the operating system reports no network
- **THEN** the status bar says the suite is unavailable offline, and no download is attempted

### Requirement: Installation progress is visible and cancellable

During an accepted acquisition, the bar SHALL show progress against the size in the signed manifest and SHALL offer
Cancel. Cancelling, a failed transfer, a digest mismatch or an overrun of the declared size SHALL discard the partial
download, SHALL clear the pending activation, and SHALL leave the suite missing with its reason and a retry.

#### Scenario: Cancelled download

- **WHEN** the person cancels an acquisition in progress
- **THEN** the partial file is discarded, nothing is granted, and the suite shows as missing with Retry

### Requirement: Activation follows the contribution's tier

A granted suite's language servers, debug adapters and tools SHALL become available in the same session. Its add-ins
SHALL load at the next start, and the bar SHALL offer to restart.

#### Scenario: A suite carrying an add-in

- **WHEN** a suite with an add-in contribution is granted
- **THEN** its host-run contributions are available at once, and the bar offers a restart for the add-in

### Requirement: The offer's text is the host's own

Every string on the bar and in the consent dialog SHALL be a localization key, present in every shipped pack. The
suite SHALL be named by the publisher identity verified from its signature chain, beside the manifest's display name.
Where a suite would take over file patterns, the bar and the dialog SHALL name the current claimant of those patterns
as the language-server registry names it, and SHALL NOT name a language or server that is not the current claimant.

#### Scenario: A manifest's display name imitates another publisher

- **WHEN** a manifest's display name names a publisher other than the one its signature chain verifies
- **THEN** the bar and dialog show the verified publisher beside the display name

#### Scenario: Another server claims the patterns

- **WHEN** a suite would take over a file pattern that a user-configured server claims on this machine
- **THEN** the bar and dialog name that server as the current claimant

### Requirement: The consent dialog's text can't be relabelled or spoofed

The consent dialog's strings SHALL be protected trust strings that a profile, or a package other than a first-party
one, MUST NOT relabel. Every value it shows that the host hasn't checked against an ASCII grammar SHALL be shown as
literal data, uncut, with control characters, Unicode bidirectional controls, zero-width characters and line breaks
shown as escapes. Download hosts SHALL be shown in their ASCII form.

#### Scenario: A value carries a bidirectional control

- **WHEN** a manifest's display name or a command argument contains a right-to-left override
- **THEN** the dialog shows the character as an escape, and the text around it keeps its order

#### Scenario: A profile relabels a consent line

- **WHEN** the selected profile carries a translation of one of the consent dialog's strings
- **THEN** the dialog shows the host's own text for that string

#### Scenario: A host name in Unicode

- **WHEN** a manifest allows a download host written with non-ASCII characters
- **THEN** the dialog names the host in its ASCII form

### Requirement: The consent dialog declines by default and refuses automation

The consent dialog's default action, Escape and its close box SHALL decline, and Enter pressed without moving focus
SHALL decline. The dialog SHALL be marked as a security prompt: automation replies MUST NOT say how to answer it, and
no automation action SHALL answer it.

#### Scenario: Escape

- **WHEN** the person presses Escape in the consent dialog
- **THEN** the offer is declined, and nothing is downloaded or granted

#### Scenario: Enter on opening

- **WHEN** the consent dialog opens and the person presses Enter without moving focus
- **THEN** the offer is declined, and nothing is downloaded or granted

#### Scenario: An automated caller meets the consent dialog

- **WHEN** an automation reply describes an open package consent dialog
- **THEN** it says the answer is the person's, and gives no instruction for answering it
- **AND** an automation action aimed at the dialog's choices is refused
