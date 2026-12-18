# First-start suite offers: design

## Scope and boundary

This change designs the offer that a profile's suites get at first start (#2904). It builds on the package format
([`2026-11-03-package-format`](../2026-11-03-package-format/design.md), "A1" to "A7" below), and changes none of
its accepted choices. Three corrections it needed were made in that change on 2026-12-17: A3's revocation address,
A3's pipe direction and A4's administrator settings file. So was one addition, for shape (b): A4's artifact folder
and A3's `${artifactDir}` token.

- **Package-format keeps** the installer, the envelope and signatures, consent identity, acquisition, the cache and
  the two profiles requirements in its own delta.
- **This change carries** package-format's §8 reconciliation with the profiles design, the per-suite state model,
  the offer, the first grant's revocation check, and the pilot's mapping onto RDCore's published release.

The supervisor agreed this boundary on 2026-12-14, and accepted section 2 on 2026-12-17, so package-format's §8 task
is ticked.

## What was checked (2026-12-14, main at 01e6fc9a1 unless marked)

- **The default profile is `neutral`, and selection isn't remembered.** `ProfileCatalog.DefaultId` is `neutral`
  (`IDE/HexIDE/IDE/Profiles/ProfileCatalog.cs:13`), and the live profiles spec says "Selection SHALL NOT be
  persisted". So nothing yet makes a first-time user run under a profile that names a suite. That was
  `q-2904-profile-source-1214`, and the mechanism below doesn't depend on its answer. Jen chose A on 2026-12-18:
  see section 1's built-in profiles.
- **Built-in profiles are single embedded JSON files** (`IDE/HexIDE/IDE/Profiles/Builtins/*.json`, indexed at
  `ProfileCatalog.cs:16`). They carry no bundle folder to hold a suite envelope today.
- **`brand.json` can set a default profile only for another product.** It refuses HexIDE's own id
  (`IDE/HexIDE/IDE/DistributionDescriptor.cs:124-130`).
- **There's no IDE-wide notice bar.** Session notices go into the window title (`IDE/HexIDE/MainViewViewModel.cs:218-232`)
  and the status bar (`:3048-3071`). The code editor has its own per-document banners. The offer bar is new chrome,
  and #2820's language-pack offer will share it.
- **The revocation list has a default address:** `SettingsDefaults.RevocationListUrl` is
  `https://hexide.io/revocations.json` (`IDE/HexIDE.Core/IDE/SettingsDefaults.cs:66`, from #4022). Package-format's
  A3 said null until 2026-12-17, when it was corrected. So that blocker on #2904 and #2820 is cleared. The refresh at
  start runs only when an add-in package is installed (`IDE/HexIDE/Addins/AddinRegistry.cs:152-154`), and fails open
  after 3 seconds. So a first acquisition gets no fresh list unless the offer makes its own fetch (section 5).
- **HexIDE runs on .NET 11** (`IDE/Directory.Build.props:4`, `net11.0`). The Windows installer, `setup.exe`, wraps
  the self-contained build (`.github/workflows/publish.yml:599`, `bin/sc`), which carries .NET privately.
- **RDCore publishes releases.** v0.4.1-alpha (2026-12-12) has archives for win-x64, win-arm64, linux-x64,
  osx-x64 and osx-arm64, each with a `<name>.release.json` beside it, and a `SHA256SUMS` over all of them. For
  win-x64, its `release.json` gives:
  - framework-dependent, needing Microsoft.NETCore.App **11.0.0** or later;
  - 471 files, 495,316,784 bytes expanded;
  - a largest file of 89 MB, a longest path of 95 characters and a deepest of 8 levels, all ASCII. So A1's limits
    hold.

  #2904's "no published build, win-x64 only" and package-format's "framework-dependent on net10.0" are out of date.
- **RDCore's side, from its public repositories at tags RDCore `v0.4.1-alpha` and RDCore.SDK `v0.4.0-alpha`**
  (located by the rdcore session, 2026-12-14):
  - `release.json` is RDCore's own format: "the machine-readable description of the release", schema 1 (RDCore's
    `RELEASING.md`, "What's in an archive"). It gains fields between releases.
  - RDCore's releases are framework-dependent (`RELEASING.md`, "What a release is" and "Known limitations"), and
    its release tooling builds only that (`PlatformPublish.ps1`, `--self-contained false`).
  - The language server is the pipe's *server*: it creates the named pipe and waits for the client
    (RDCore.SDK's `RDCore.SDK/Server/RDCoreServerApp.cs`, `CreateServerPipeAsync`), named by `--pipe-name`
    (`RDCore.SDK/Server/Configuration/SdkServerOptions.cs`).
  - `platform-settings.json`, at the platform's root, holds RDCore's execution policy, and RDCore's documentation
    describes administrators setting it there (`docs/building-on-rdcore.md`). It is in the published
    `rdcore-0.4.1-alpha-win-x64.release.json`'s `files`, the hashed list.

## 1. The profile member

`profile.json` gains one optional member, `suites`:

```json
"suites": [
  { "package": "rdcore.platform", "version": "0.4.1-alpha", "manifest": "suites/rdcore.platform" }
]
```

- **`package`** is a package id under A5's grammar. **`version`** is an exact SemVer 2.0 version, under A7's grammar.
  Ranges, wildcards and "latest" are refused, as Jen decided on 2026-11-03.
- **`manifest`** is a folder inside the bundle, under the catalogue's portable reference rules. It holds A1's six
  envelope files: `package.json`, `package.sig`, `publisher.json`, `publisher.sig`, `intermediate.json` and
  `intermediate.sig`. They're read by name. The folder is never enumerated, so anything else in it is never read,
  which keeps the catalogue's rule of reading only what a manifest declares.
- **At most 8 entries.** No two may name the same `package`, and no two may name the same `manifest` folder.
- **The profile loader checks only the shape.** It checks the member, the references, containment and the
  envelope's file set. It reads the six files through the contained reader, under its 1 MiB per-file cap, and keeps
  their bytes in the snapshot uninterpreted. A suite manifest names archive digests, not every extracted file, so it
  stays far under the cap. A shape error refuses the profile like any other member's, with exit code 2.
- **Trust is the package code's, and it fails per suite.** The signature, chain, revocation, publisher namespace,
  package-id match and compatibility are checked by the package-format code, at the offer. A failure there marks
  that suite *refused*, and the profile's other surfaces still apply. The profile's author wrote its shape, but a
  suite's trust can change after the profile was written, by revocation or a host too old for it. One revoked suite
  shouldn't stop the IDE starting. That's the add-in registry's rule today, where a package that can't be verified
  is skipped and the rest load (`AddinRegistry.cs:157-160`).
- **Built-in profiles.** A built-in that names a suite becomes an indexed resource folder,
  `Builtins/<id>/profile.json` plus `Builtins/<id>/suites/<package>/<six files>`. Every file is listed in the
  explicit index, and nothing is enumerated.
- **The `vb6` built-in names RDCore (Jen, 2026-12-18, `q-2904-profile-source-1214`, A).** hexide.io offers two
  downloads, as #6396 describes: the core, and HexIDE for VB6, which starts in the `vb6` profile. `vb6` names RDCore at
  the exact version our release pins, so it becomes `Builtins/vb6/profile.json` plus
  `Builtins/vb6/suites/<RDCore's package id>/<six files>`. Our release moves its pin when RDCore releases, and RDCore's
  maintainer signs the manifest for each pin. The core download makes no offer: `neutral` names no suite.

## 2. Reconciling with the profiles design (package-format §8)

**The supervisor accepted this section on 2026-12-17.**

These are the exclusions in `2026-10-25-profiles-supersede-personalities/design.md`, and what holds for each:

| Profiles design | After this change |
|---|---|
| "no inheritance, composition, remote URLs or executable hooks" (line 20) | `profile.json` still has no URL. The only URLs sit in the suite publisher's signed manifest. A suite isn't a hook: nothing in it runs without the offer's accepted consent. |
| Settings defaults can't supply "server configuration" (line 60) | Still true of `settingsDefaults`. A suite supplies server configuration by proxy, under its publisher's signature. |
| `none` loads no bundle or add-ins (line 104) | `none` makes no offer and activates no suite that a profile names. Installed packages follow package-format's rules for a recovery start, not this change's. |
| Selection isn't persisted | Unchanged. Jen chose A on `q-2904-profile-source-1214` (2026-12-18): the download decides the starting profile, and nothing is remembered. |
| Built-ins and installed bundles share one shape | Kept. A built-in that names a suite becomes a folder, as an installed bundle is. |
| Directory-path selection (`--profile ./x`) | Gets the same rules. Where a profile comes from grants it no extra trust. |
| A profile carries no signature | Unchanged. A profile author's signature, if one is ever added, can't authenticate a suite (package-format's delta). |

## 3. Each suite's state

After the profile loads, and before anything is fetched or launched, every entry in `suites` resolves to exactly
one state. Another version is never used in its place without the person seeing it.

| State | When | The bar shows |
|---|---|---|
| **active** | The exact version is installed, verified and granted. | Nothing. |
| **awaiting consent** | The exact version is installed but not granted: an adopter placed it, or a pending-activation record was left by a crash (A3). | The offer, with no download. Accepting grants it. |
| **missing** | The package isn't installed. | The offer. |
| **older version in use** | Another, lower version of the package is installed and active. | The offer to update to the pinned version. "Not now" keeps the older one, and says so. |
| **newer version in use** | A higher version is installed and active. | A one-line notice and no offer. An offer never downgrades (A7). |
| **not available on this platform** | The manifest has no artifact for this platform key (A4). | A notice saying so. No Install. |
| **needs a runtime** | An artifact's runtime prerequisite isn't met (A4, and section 7). | What to install, and a Retry. No Install. |
| **refused** | The signature, chain, revocation, namespace, package-id match or compatibility check fails. | Refused, with the reason, and no Install. |
| **unavailable offline** | The operating system reports no network, and the archive isn't in the cache. | A one-line status-bar notice. Installing from a file still works. |
| **declined for this version** | The person chose "Don't ask again for this version". | Nothing. Options › Add-Ins still lists it, with Install. |

- **A pin is compared by exact version, and an installed build also by manifest hash.** A different hash at the
  same version is *refused* (A7 forbids two equal-precedence builds).
- **Remembered answers** are per user, keyed by package id, version and manifest hash. A new pin, or a re-signed
  manifest, asks again. "Not now" isn't remembered.
- **Offline is the operating system's report, not a probe.** Before the person clicks, nothing contacts any host, so
  *unavailable offline* comes only from the platform's own network-availability signal. When that signal says
  online but a host can't be reached, the failure shows after **Install**, as *missing* with the reason and a Retry.
- **A refused suite is named by the profile's package id,** with the host's own reason. Nothing from a manifest that
  failed verification is shown, not even its display name.
- **Many suites:** one bar covers them all, listing each with its state. The bar shows nothing when every suite is
  *active*, *newer version in use* or *declined*.

## 4. The offer

- **The bar is non-blocking.** It sits under the toolbars, above the documents, and the IDE stays usable behind it.
  Its buttons are **Review…**, **Not now** and **Don't ask again for this version**. Nothing on the bar downloads.
- **Review… opens the consent dialog,** the disclosure A3 lists:
  - commands, arguments and environment;
  - files read and written;
  - download hosts and size;
  - the licence and digest provenance;
  - the runtime's identity;
  - which file patterns it takes over, and from whom.

  Accepting there is the accepted offer. It writes A3's pending-activation record, and only then does the download
  start.
- **What runs meanwhile.** Where the suite takes over file patterns from a current owner, the bar says what stays in
  use until it's installed: "<patterns> keep using <current claimant>". The claimant's name is read from the
  language-server registry on this machine, never written into the string. So the line names whatever claims those
  patterns here, which may not be the bundled server. That replaces #2904's "Use the built-in server" button: "Not
  now" already means that, and a button for it would be language-specific.
- **Progress** shows in the bar, as bytes against the manifest's size, with Cancel. Cancel, a failure, a digest
  mismatch or a size overrun discards the partial file (A4), clears the pending record, and leaves the suite
  *missing*, with the reason and a Retry.
- **Activation.** A suite's host-run contributions (language servers, debug adapters, tools) activate as soon as it
  is granted. Its code contributions, add-ins, load at the next start, and the bar then offers **Restart now**.
  On main, `LoadPackage` has one caller, the load at start (`AddinRegistry.cs:164`).
- **Wording.** Every string is a localization key in every shipped pack. The suite is named by the publisher's
  verified identity from the chain, beside its manifest's display name, so a manifest can't pose as another
  publisher. The trust lines are the host's own, A2's protected strings.
- **Automation.** The bar is in the visual tree, and its state can be read. The consent dialog is a security prompt.
  Automation replies never say how to answer it (#1121), and no automation verb answers it.
  - Read 2026-12-14: `OpenDialogs.IsSecurityPrompt` recognises only a `MessageBox` with `IsSecurityPrompt` set
    (`IDE/HexIDE/Automation/OpenDialogs.cs:87`). Today's add-in consent dialog is a separate view model,
    `AddinConsentDialogViewModel`, so it isn't recognised. hexide-mcp confirmed this by reading, and filed #6996
    (security): one marker on every security prompt's view model, and every automation verb refusing a marked prompt,
    in every build.
  - The package consent dialog carries #6996's marker. This design depends on #6996, and adds no second mechanism.

## 5. The first grant's revocation check (security review item 1)

A3 asks for "a fresh fetch of the revocation list" before a newly acquired build's first grant, and nothing on main
makes it when no package is installed yet (section "What was checked"). The fetch is made by the offer flow, after
**Install** and before the download starts. Its failure behaviour is decided here explicitly, not inherited from the
startup refresh's fail-open, which exists for builds already granted.

- **A download fails closed.** If the fresh fetch fails, nothing is downloaded or granted. The dialog says the
  revocation status couldn't be checked, and offers Retry. The reasoning: a download needs the network, so a failed
  fetch at that moment means hexide.io is unreachable or is being blocked, and that's exactly when a revoked build is
  most worth refusing. The timeout is 15 seconds, not the startup's 3: the person is waiting on a download anyway.
- **An install from a local file tries the fetch too, and if it fails, proceeds against the newest list held.** That
  list is the cached copy, or else the release's bundled one. The dialog states the list's issue date, and says the check will be repeated once the IDE
  is online. That install's grant records which list it was checked against. The next successful refresh re-applies
  the list, and a revocation then refuses the build as it would any installed one. An offline machine can only ever
  install from a file, so refusing here would mean it can't install at all.
- **An adopter-bundled archive** counts as a local file.
- **Every list is verified against the root before use,** whether fetched, cached or bundled. A list that fails
  verification counts as no list: a download then fails closed, and a local-file install falls back to the
  next-newest list that verifies.
- **No rollback.** A fetched list whose issue date isn't newer than the newest verified list already held is
  refused, and the held one stays in use. The bundled list counts as held. Main's store already does this for the
  startup refresh (`IDE/HexIDE/Addins/RevocationStore.cs:114-116` ignores a fetched list that isn't newer, and
  `:229` keeps the newer of the cached and bundled lists). The offer's fetch goes through that same store, not a
  second fetcher.
  - **A fetch that reaches the list but finds nothing newer counts as a successful check.** The held list is then
    the newest one HexIDE has seen.
  - **The residual risk:** a blocker that keeps serving the held list, or an older one, hides a revocation issued
    since. The list can't say how fresh it must be. That is #311 (open), and this design doesn't close it.
- **Rejected:**
  - proceeding for downloads with only a warning, since that is fail-open at the consent boundary;
  - refusing local-file installs offline, since an offline machine would then never install a suite.

### After Install, step by step (for the supervisor's review, 2026-12-17)

What the consent dialog does between **Install** and the download, and what each outcome says. Every string is a
`Str.Dialog.PackageConsent.Revocation*` key, protected like section 6's, so only a first-party package can relabel
it. Braces are placeholders, filled as section 6 fills them.

1. **Install writes A3's pending-activation record:** package id, version, manifest hash and time.
2. **The check starts in the same dialog.** Its buttons give way to a progress line, "Checking that {display name}
   hasn't been revoked…" (`RevocationChecking`), and **Cancel**.
   - The fetch is `RevocationStore.RefreshFromUrl`, the store the startup refresh uses
     (`IDE/HexIDE/Addins/RevocationStore.cs:83`), with a 15-second timeout.
   - It reads the user's own `revocationListUrl`. A profile can't set that (`ProfileBundleLoader.ExcludedSettings`),
     and neither can a package.
3. **The fetch reaches the list.** Whether or not the list is newer, that counts as a successful check, as above. The
   build is checked against the newest verified list:
   - **not revoked:** the dialog closes, and the download starts, with its progress on the bar (section 4);
   - **revoked:** "{display name} {version} has been revoked, so HexIDE won't install it." (`RevocationRevoked`), with
     **Close**. The revocation's reason follows, when the list gives one, as literal data (section 6). The pending
     record is cleared, and the suite is *refused*, with that reason, until a build the list doesn't revoke is named.
4. **The fetch fails, for a download:** "HexIDE couldn't check whether {display name} has been revoked, so it hasn't
   downloaded anything. It downloads a package only after checking it against a fresh revocation list. Check your
   connection, then try again." (`RevocationCheckFailed`), with **Retry** and **Close**.
   - **Retry** runs step 2 again, under the same pending record. No second consent is needed: the manifest hash is
     the one accepted.
   - **Close** clears the pending record. The offer stays, so **Review…** asks again.
5. **The fetch fails, for a local file:** the install goes on against the newest list held. The dialog already showed
   that list's issue date (section 6, line 12), and the grant records it. Once the install is done, the bar says
   "{display name} is installed. HexIDE checked it against the revocation list issued {date}, and will check again
   when it's online." (`RevocationHeldInstalled`).
6. **Cancel during the check** is Close after a failure: nothing is downloaded, the pending record is cleared, and the
   offer stays.
7. **Revocation checking is off,** because the user's settings file sets `revocationListUrl` blank. The store already
   skips the startup refresh then (`IDE/HexIDE/Addins/AddinRegistry.cs:153`). A download fails closed: "Revocation
   checking is turned off in your settings, so HexIDE won't download {display name}." (`RevocationDisabled`), with
   **Close**. A local-file install goes on against the newest list held, as in step 5.

- **Automation:** the dialog keeps #6996's security-prompt marker through every step. Automation can't press Retry or
  Cancel either, because each one decides whether the download goes ahead.
- **The pending record never outlives the dialog,** except across a crash. Then A3's rule applies: a pending record
  found at start, whose install never completed, asks again.

## 6. Consent wording (security review item 2)

**This section is the dialog as it will be worded, line by line, for the supervisor's review before any of it is
built** (2026-12-17). Package-format A3 lists what one consent per package build discloses, and A4 adds the hosts and
provenance. This section says how each is worded and laid out, and what text a publisher controls.

### Where the text comes from

- **Every line is the host's own string,** a localization key under `Str.Dialog.PackageConsent.*`, with placeholders
  filled from:
  - the signed manifest, which has already passed the signature and revocation checks (A3's offer flow);
  - the verified chain;
  - this machine: the language-server registry and the runtime that was found.

  Nothing is fetched to build the dialog (A4).
- **Every `Str.Dialog.PackageConsent.*` key joins `BrandText.TrustVerdictKeys`.** A profile, or any package but a
  first-party one, can't relabel any line, as today's add-in consent can't be relabelled (A2). A translation that
  reworded "taking them over from" could hide a takeover as surely as one that reworded Allow.
- **Every placeholder is shown as literal data, except a value the host has checked against an ASCII grammar.** The
  exceptions are a package id (A5), a version (A7), a platform key (A4) and a host in its ASCII form. Everything else
  is someone else's text:
  - **the publisher's:** the display name, the licence expression, commands, arguments, environment names and
    values, the working directory, the declared files and patterns, and the "computed by" name;
  - **this machine's:** the current claimant's name, which the add-in or configuration that registered the server
    chose, and a path found on disk.

  Each is filled into a placeholder, never into a sentence's grammar, with:
  - **Unicode controls shown as escapes,** such as `\u202E`: control characters, the bidirectional controls U+202A to
    U+202E and U+2066 to U+2069, and zero-width characters. Otherwise a value could reorder the line around it.
  - **Line breaks shown as `\n`,** so a value can't start a line that looks like the host's.
  - **Nothing cut.** A long value wraps inside the scroll region (see Behaviour). Arguments are shown one per line, so
    where one ends and the next begins is visible.
- **Hosts are shown in their ASCII form** (IDNA, `xn--`), as the request will name them. A4 doesn't restrict `hosts`
  to ASCII, and a lookalike Unicode host is the classic spoof.
- **This dialog is for a signed package.** An unsigned `local.` package, under #2945's opt-in, gets the same dialog
  with two changes, as today's add-in dialog does:
  - line 2's publisher line becomes "No verifiable identity — unsigned developer build." (`Unsigned`);
  - the unsigned warning sits above the access line (`UnsignedWarning`).
- **The publisher is named twice, from two sources.** The verified identity comes from the chain. The manifest's
  display name sits beside it as the publisher's own words, so a manifest can't pose as another publisher
  (section 4).

### The dialog, top to bottom

The English text below is what the keys hold. Braces are placeholders. Every line marked *only when* is left out
otherwise, never shown empty.

1. **Title:** "A package is asking to install" (`Title`).
2. **What and whose:**
   - "{display name} {version}", with the display name in bold;
   - "Package {package id}" (`PackageId`), since the grant is keyed on it;
   - the existing verified-publisher line, as its own key: "Verified publisher: {publisher}" (`VerifiedPublisher`);
   - **Trust details…**, today's chain inspector.
3. **Why it's offered,** one of:
   - *only when a profile made the offer:* "Your profile {profile id} asks for it." (`OfferedByProfile`);
   - *only for an install from a local file:* "From the file {file name}." (`OfferedByFile`).

   Section 10's workspace origin gets its own key when it's specified.
4. **The access line, by the package's tier (A2):**
   - **code tier:** "If you allow it, this package adds code to HexIDE with full access to your computer: it can read
     and change your files and settings, use the network, and download and run other programs. Only allow packages
     you trust." (`AccessCode`). This is section 8's item 4 wording, which today's add-in dialog already uses
     (`Str.Dialog.AddinConsent.AccessWarning`).
   - **host-run tier:** "If you allow it, HexIDE runs the programs below with your access to your computer: they can
     read and change your files and settings, use the network, and download and run other programs. Only allow
     packages you trust." (`AccessHostRun`)

   A data-tier package has no consent dialog (#2820's language packs).
5. **What it downloads** (`DownloadsHeading`: "Downloads"). One line per artifact for this platform:
   - "{size} from {host}" (`DownloadLine`). The size comes from the manifest, as A4 enforces it. The host is the
     publisher-facing URL's.
   - *Only when the manifest allows other hosts:* "It may be redirected to {hosts}" (`DownloadRedirects`), naming
     every host in `hosts`.
6. **What it runs** (`RunsHeading`: "Runs"). One block per host-run contribution:
   - "{command} {arguments}", in a monospace run, with tokens shown unexpanded, such as `${installDir}`.
   - *Only when it sets one:* "with {NAME}={value}" (`EnvironmentLine`), one per variable.
   - "in {working directory}" (`WorkingDirectoryLine`).
   - *Only when argv holds a workspace token:* "{token} changes with each workspace." (`WorkspaceTokenNote`).
7. **Files** (`FilesHeading`: "Reads and writes"): the manifest's declared reads and writes, one per line, as A3 lists
   them.
8. **Takeover, *only when the suite declares patterns* (A5):** "Claims {patterns}, taking them over from
   {claimant}." (`Takeover`). One line per current claimant. The claimant is named as the language-server registry
   on this machine names it, and is never in the key's text. A pattern nothing claims yet reads "Claims {patterns}."
   (`ClaimsUnowned`).
9. **The runtime, *only when an artifact declares one* (A3):** "Uses the .NET runtime at {root}, version {major}.x.
   HexIDE recognises it by its location and version, not by its contents." (`RuntimeDotnet`). Node has its own key
   (`RuntimeNode`): "Uses Node.js at {path}. HexIDE recognises it by its location and contents. It can't check Node's
   version without running it, so confirm it's {minimum} or later." That follows A3, where a detected executable's
   identity is its absolute path and SHA-256, and A4, where Node is never presented as verified.
10. **Provenance, one per artifact (A4):**
    - "Checksum: provided by the publisher, at {checksum host}" (`ProvenancePublisher`);
    - or "Checksum: computed by {who}" (`ProvenanceComputed`).

    Then, once: "Either way, you're trusting the publisher's signature, not this label." (`ProvenanceTrust`)
11. **Licence, one per artifact:** "Licence: {SPDX expression}" (`Licence`), shown exactly as the manifest gives it,
    such as `GPL-3.0-only`.
12. **Revocation, *only for an install from a local file* (section 5):** "Checked against the revocation list issued
    {date}. HexIDE checks again when it's online." (`RevocationHeld`). A download has no line: its check comes after
    **Install** (section 5), and its wording is section 5's.
13. **Buttons:** **Don't install** (`Decline`) and **Install** (`Accept`).

### Behaviour

- **Lines 1 to 4 and the buttons are always visible.** Lines 5 to 12 scroll in a region of their own, where long
  values wrap, so a long list of commands or hosts can't push the access line or the buttons out of view.
- **Decline is the default.** It's the default button, and Escape and the close box decline too. Declining starts
  nothing (A3).
- **No accept by keyboard default.** Enter, pressed without moving focus, declines.
- **#6996's security-prompt marker is on the dialog's view model,** so every automation verb refuses it, and no
  automation reply says how to answer it (section 4).
- **Accepting** writes A3's pending-activation record. Then section 5's revocation fetch runs, and only then the
  download.
- **The text tells the truth as of the manifest.** A suite whose manifest changes is asked again, by A3's invalidation,
  so the dialog never stands for bytes it didn't show.

### Rejected

- **Install as the default button.** A consent should take a deliberate click. Today's add-in dialog marks neither
  button as default (`IDE/HexIDE/Forms/Views/AddinConsentDialog.axaml`; read, not run).
- **Collapsing commands and hosts behind a "Details" toggle** with only a summary visible, or cutting long values. The
  disclosure is the point, and the scroll region keeps it readable without hiding any of it.
- **Publisher-written descriptions in the dialog.** A manifest's free-text description stays out of the consent. Only
  the display name is shown, as data.

## 7. Runtime prerequisite

RDCore v0.4.1 needs Microsoft.NETCore.App 11.0.0 or later. HexIDE's framework-dependent download needs the same
runtime, so its users already have it. HexIDE's self-contained download carries .NET privately, so the machine may
have no shared .NET 11. **The Windows installer installs the self-contained build** (`publish.yml:599`), so on
Windows this is the common first-run path, not an edge case. A self-contained app folder can't serve as another program's `DOTNET_ROOT` either: it has no
shared-runtime layout (reasoned, not checked).

The options:
- **(a) Name the missing runtime and link to its install.** The suite shows *needs a runtime*, with a Retry. The link
  is a fixed Microsoft address in HexIDE's own strings, never a URL from the manifest. That stops a publisher
  steering anyone to a "runtime" of its choosing.
- **(b) Acquire the runtime as a second consented item.** Microsoft's runtime would be the first artifact acquired
  outside HexIDE's chain. A4 says "installing a runtime automatically is not authorised", so this needs Jen.
- **(c) The suite ships self-contained.** That is RDCore's call. Its releases are framework-dependent today
  (`RELEASING.md`), and nothing here says what RDCore plans.

**The design proceeds on (a)**, the floor. Because the Windows installer is self-contained, (a) means most
first-time Windows users meet an "install .NET 11 first" step before RDCore installs. So on the Windows installer
RDCore's first install takes one named step outside HexIDE, and the design says so rather than claiming otherwise.

That breaks the goal's promise, so the supervisor put it to Jen (2026-12-14), on `q-2904-runtime-1214`. Its options,
the supervisor's recommendation first:
1. Ask RDCore for a self-contained build, through a draft for Mat that rdcore sends.
2. Have HexIDE's Windows installer chain Microsoft's .NET 11 runtime installer as a prerequisite. The person runs
   HexIDE's installer, and the IDE fetches nothing, so it's a packaging change for #6380, not A4's forbidden case.
3. Option (b): the IDE acquires the runtime, which needs A4 changed.
4. Accept the step for now.

**On 2026-12-17 Jen clarified that #6380's "one click" means low friction for white-label builds,** not a literal
click count (`q-2904-pilot-shape-1214`'s thread). Under that reading, one named step with a fixed link and a Retry
is low friction rather than a dead end. So the recommendation on `q-2904-runtime-1214` became option 4, which is
this design's floor and needs no new work.

**Jen chose option 4 on 2026-12-18: accept the step for now.** Revisit at v1, or when RDCore's release plans change.
Option 1 goes to RDCore as a suggestion, a self-contained build beside the framework-dependent one, and nothing here
waits on it.

## 8. The pilot: RDCore (security review items 3 to 5)

### What RDCore ships today

Read in RDCore for HexIDE's `README.md` at its public tag `v0.4.0-alpha` (2026-12-14): the add-in's parts, the
platform lookup order and the install folder. The rdcore session checked the add-in's v0.4.0-alpha release package
against it. **The add-in already installs RDCore's platform itself.**
- **The add-in package** carries `RDCore.HexIDE`, `RDCore.PlatformInstaller` and the protocol assembly, and no
  platform.
- **When an RDCore project opens, or a run starts,** the add-in looks for the platform, in this order:
  1. its `platformRoot` setting;
  2. RDCore's folder in the person's local application data;
  3. an `rdc` on `PATH`, which it asks about using;
  4. otherwise, it downloads the newest compatible release from RDCore's GitHub releases, once the person agrees.
- **What it checks:** the hosts, HTTPS and the checksum. It offers only a release whose protocol version suits the add-in.
- **It installs into that local-data folder, and puts `rdc` on the person's `PATH`.** It installs nothing while an
  RDCore already on the machine is in use.

So the earlier draft of this section, where HexIDE acquires RDCore's platform into its own package directory, would
give two copies and two consent prompts: HexIDE's, then the add-in's, which wouldn't find HexIDE's copy. The rest of
this design (the offer, the states, revocation and consent) is unaffected. What changes is what the pilot's suite is.

### Two shapes

**Jen chose (a) for the pilot on 2026-12-17, with (b) as the target** (`q-2904-pilot-shape-1214`). Shape (a) leaves
the platform at a version the add-in picks, which loosens her exact-version decision of 2026-11-03
(`q-2848-suite-deps`) for the platform, and she accepted that for the pilot. The supervisor passed items 3 to 5
below on 2026-12-14.

- **(a) The suite is RDCore's add-in, and the add-in installs the platform** (the pilot, Jen's choice). The profile
  names RDCore's add-in package at an exact version, signed by RDCore's publisher. HexIDE's offer installs that, and the
  add-in's own installer gets the platform, as it does today.
  - Works with RDCore as it ships, and asks RDCore for nothing new.
  - HexIDE's exact pin covers the add-in only. The platform's version is the add-in's choice: the newest release whose
    protocol suits it.
- **(b) The suite carries the add-in and the platform, and HexIDE acquires both** (the target). HexIDE then tells the
  add-in where
  the platform is.
  - One consent, an exact pin on both, and HexIDE's revocation list covering both.
  - Needs RDCore's add-in to take the platform's location from HexIDE, so it's an ask of RDCore, through rdcore and a
    draft for Jen.
  - The mapping below is for this shape.

### How the two consents compose (item 3)

Under shape (a):
1. **First start:** HexIDE's bar, then its consent dialog for the add-in, a code-tier package. Accepting installs and
   grants the add-in. It loads at the next start (section 4).
2. **The first RDCore project opened, or the first run:** the add-in's own question, about downloading the platform.
   That is the add-in's dialog, worded by RDCore.

- **The order:** HexIDE's always comes first. The add-in can't ask anything until HexIDE has granted it.
- **What each one covers:**
  - HexIDE's dialog says the add-in may download and install further programs itself, and change settings
    (item 4);
  - the add-in's dialog says which program and from where.
- **Declining:**
  - HexIDE's: nothing is installed.
  - The add-in's: the add-in stays installed, and RDCore's language support is unavailable until the person agrees or
    locates an RDCore. HexIDE leaves nothing half-installed. Whether the add-in's own installer does is RDCore's
    design, and isn't checked here.

### What HexIDE's add-in consent discloses (item 4)

When this section was written (2026-12-14), the code-tier wording was "If you allow it, this add-in runs with full
access to your computer: it can read and modify your files and use the network."
(`Str.Dialog.AddinConsent.AccessWarning`). It didn't say an add-in can download and run other programs, or change
settings such as `PATH`. Main now carries the recommended wording below in that key (read 2026-12-17 at be123f63e,
`IDE/HexIDE/Localization/Packs/en.json:773`), and section 6's `AccessCode` follows it.

**Recommended: say it plainly for every code-tier add-in.** For example: "...it can read and change your files and
settings, use the network, and download and run other programs." An add-in at full user rights can do all of these,
whether it declares them or not.
- **Rejected as the only disclosure: declarations in the manifest** ("downloads programs", "changes PATH"), shown in
  the dialog. A code-tier add-in has no sandbox, so nothing holds it to its declarations. A dialog that named only
  what was declared would read as a limit that isn't one.
- **Possible later, as an addition:** a declaration shown as the publisher's own statement, beside the plain wording.

### Revocation (item 5)

- **Shape (a):**
  - HexIDE's revocation list covers the add-in, by its publisher, key and build. HexIDE never saw the platform the
    add-in fetched, so its list says nothing about it.
  - **A revoked add-in** is refused at load, so nothing in HexIDE starts RDCore's platform. The platform stays in its
    local-data folder, and `rdc` stays on the person's `PATH`.
  - HexIDE says so in the revocation notice: what it can't remove, and where it is. It doesn't delete another
    program's install.
- **Shape (b):** the platform is in the signed manifest, so HexIDE's list covers it too, and a revoked platform build
  is refused before launch (A3).

### The mapping, for shape (b)

This mapping is illustrative: a manifest built from `release.json` (schema 1). It is not an RDCore manifest, and the
key fields are RDCore's own, which grow between releases.

| `release.json` | Package format |
|---|---|
| `version`, `rid` | `version`, and the artifact's platform key (A4's closed set includes all five of RDCore's RIDs) |
| `SHA256SUMS` line for the archive | The artifact's archive digest, provenance *publisher-attested*, with the checksum URL |
| `files[]` (path, size, sha256) | A source for generating the signed manifest. `release.json` and `SHA256SUMS` are unsigned, so they bind nothing themselves: the publisher's signature over the HexIDE manifest does (A4) |
| `runtime` | `{"kind":"dotnet","minimumVersion":"11.0","rollForward":"minor"}` |
| `launch.languageServer.path` | The `languageServer` contribution's command, under `${artifactDir}` |
| `launch.languageServer.workingDirectory` | `${artifactDir}/RDCore.LanguageServer`, inside the verified tree |
| `{platformRoot}` | `${artifactDir}`, under shape (b) only (settled 2026-12-17, package-format A4, "Where a downloaded artifact is extracted"). RDCore needs the extracted archive's own root, where `rdcore.json` sits at the top; a parent folder fails RDCore's check. A download-route artifact extracts to a folder of its own in the version directory, named from its archive digest, so no declared name reaches the path. The name is checked against A5's segment grammar; extraction refuses any entry that would land outside the folder, absolute paths, `..` and links included; a folder of that name that is a link is refused; and two contributions with one archive digest share the folder only when it verifies, or it's extracted again. |
| `{clientProcessId}` | `${pid}`: the IDE process that holds the pipe and sends `initialize`, never a launcher or guard that could outlive it |
| `{pipe}` | `${pipe}`, a bare name, fresh per launch |
| `{workspaceUri}` | `${workspaceUri}`, after argv position 0, always absolute: a relative path would resolve against the server's own folder |

**Two corrections to package-format, made there on 2026-12-17:**
- **The pipe's direction.** A3 says the host creates and names the pipe and the server connects to it. RDCore's
  server is the pipe server, and HexIDE connects as the client. PowerShell Editor Services is the same in #6975
  (`NamedPipeRole.Connect`). Main's transport already has both roles (`IDE/HexIDE.Lsp/Transports/NamedPipeLspTransport.cs:19-26`),
  and `lsp-servers.json` already declares it as `pipeRole`, `connect` by default, where the server owns the pipe, or
  `listen` (`docs/language-servers.md`, its field table). So A3 now has the manifest carry the same `pipeRole`. In
  both roles the host chooses the name.
- **An administrator's settings file inside a verified tree.** This is a design interaction, not a fault of the
  provider's. RDCore's documentation describes administrators setting its execution policy in `platform-settings.json`
  at the platform root (`docs/building-on-rdcore.md`, at `v0.4.1-alpha`), and that file is in the release's hashed
  `files`. So under A4's option (b), HexIDE's per-launch re-verification would read a deliberate administrator's
  edit as *modified since install*. HexIDE must not treat it as tampering.
  - Package-format's A4 now lists it as open, beside `Extensions`, with two ways out: let a manifest name a file an
    administrator may change, re-hashed and shown in the grant rather than refused, or let a provider keep such
    settings outside the tree.
  - This is a second case like A4's open `Extensions` question. Under shape (a) in this section it doesn't arise,
    because HexIDE doesn't verify a tree the add-in installed.

## 9. What RDCore would publish

None of this is asked of RDCore's maintainer by this change. Asks go through Jen, on RDCore's timetable, once
package-format's install slices exist.
- **Shape (a): the add-in as a package** in the package format, signed with RDCore's publisher key, at each version
  HexIDE pins. Today it ships as a zip with a `.sha256`, extracted into HexIDE's `addins` folder by hand.
- **Shape (b), additionally:** a HexIDE package manifest for the platform per pinned release, derivable from
  `release.json` and `SHA256SUMS`, and the add-in taking the platform's location from HexIDE.
- **A publisher record carrying the `rdcore.` namespace** (A5), issued at a HexIDE signing ceremony. The record from
  the add-in re-pack for #4109 predates the namespace field, so it needs re-issuing.
- **Answers on the two corrections above:** an RDCore policy file outside the install tree, and the pipe's direction
  as RDCore implements it. The second is already measured, so it needs no ask.

## 10. Workspaces and language packs

- **A workspace descriptor** (`.ideconfig`, #1206) may name suites too (#6396, 2026-12-07). It gets the same states,
  bar and consent, tagged with its origin, and no more trust than a profile. This change doesn't specify the
  descriptor.
- **#2820's language-pack offer** shares the bar, the remembered answers and the offline rule. A language pack is
  data tier, so it has no consent dialog: its bar installs on **Install and restart**. #2820's index question stays
  in #2820.

## Alternatives considered

- **The suite's own add-in downloads its server.** The earlier draft rejected this as the first-start path, because
  every adopter would re-implement verification and consent, and a profile without an add-in couldn't use it. Both
  costs are real. But it's what RDCore ships today, so it's shape (a) in section 8, recommended for the pilot, with
  shape (b) as the target.
- **A modal dialog at start.** Rejected: #2820's rule is a non-blocking offer, and a first-time user's first sight of
  the IDE shouldn't be a security dialog.
- **Install on the bar's button, without the dialog.** Rejected: the bar can't hold A3's disclosure, and accepting
  without it isn't informed consent.
- **Follow the publisher's newest release.** Rejected by Jen's exact-version decision (2026-11-03) for anything HexIDE
  acquires. Under shape (a), the add-in's own installer does follow RDCore's newest compatible release. That's the
  add-in's behaviour, under its own consent, not HexIDE's pin.
- **Refuse the whole profile when one suite fails trust.** Rejected: a revoked suite would stop the IDE starting
  under any profile that names it (section 1).

## Sizes (T-shirt)

| Slice | Size | Depends on |
|---|---|---|
| The `suites` member, shape validation, the built-in folder index | S | none |
| Suite state resolution (section 3) | M | #1208's install slice |
| The notice bar region, shared with #2820 | M | none |
| The package consent dialog, extending today's add-in consent | M | package-format's consent identity |
| Download, the first-grant revocation fetch, progress and cancel | L | #1208's acquisition slice |
| The pilot against a loopback fixture, then RDCore's real release | M | the above, and RDCore's signed manifest |
