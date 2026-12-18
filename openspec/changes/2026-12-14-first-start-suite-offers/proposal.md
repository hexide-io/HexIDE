# A profile's suites are offered at first start (#2904)

## Why

[#6380](https://github.com/hexide-io/HexIDE/issues/6380) tracks one click from download to a VB6 project running with
RDCore's language support. Its middle step is [#2904](https://github.com/hexide-io/HexIDE/issues/2904): a profile
names the provider suites it needs, and starting under it offers to install the missing ones. Jen made this design
the first slice of #6380 for the week of 2026-12-14 (q-sprint-goals-1214, goal 4).

The package format ([`2026-11-03-package-format`](../2026-11-03-package-format/)) already defines the installer,
trust, consent and acquisition that the offer uses. Its profiles delta already adds the two requirements #2904 rests
on: "Profiles carry exact-version suite dependencies" and "Missing suites require a consented first-start offer".
What it left open, and what this change supplies, is:
- **the reconciliation with the profiles design** (its §8, an unticked acceptance task);
- **the offer itself:** what each named suite's state can be, what the person sees, what they can answer, and what
  happens offline, in recovery and after a refusal;
- **the first grant's revocation check,** which its A3 asks for but which nothing on main makes when no package is
  installed yet.

## Decisions this rests on

All are Jen's, recorded on the Team Desk:
- **2026-10-30** (#2820): never download anything without a click.
- **2026-11-03** (`q-2848-suite-deps`, `q-2848-cache`, `q-2848-package-policy`): a profile names suites at exact
  versions and carries each suite's manifest, accepted only with the suite publisher's own signature. Downloads come
  only from the publisher's URL, into a per-user cache. Outside publishers sign under a publisher record that HexIDE's
  root issues.
- **2026-12-07** (`q-build-naming-6396`): only hexide.io's builds are called HexIDE. Admin's reading of that
  decision, recorded on #6396 the same day, is that #6380's one click is HexIDE's own release, whose first start offers
  to install RDCore.
- **2026-12-12** (`a-polyglot-direction-1212`): no language gets special treatment in the IDE itself. The offer is
  the same mechanism for any language. VB6 and RDCore appear only as the first case.
- **2026-12-17** (`q-2904-pilot-shape-1214`, (a)): for the pilot, the suite is RDCore's add-in, and the add-in installs
  the platform. Shape (b) is the target. On the same card's thread, Jen added that #6380's "one click" means low
  friction for white-label builds, not a literal count of clicks.
- **2026-12-18** (`q-2904-runtime-1214`, option 4): accept the .NET 11 step for now. On the Windows installer, a first
  RDCore install meets one named step outside HexIDE, with a fixed link and a Retry. A self-contained RDCore build is
  suggested to RDCore separately, and nothing here waits on it.
- **2026-12-18** (`q-2904-profile-source-1214`, A): hexide.io offers the core and a separate HexIDE for VB6 download.
  The VB6 download starts in the `vb6` profile, and `vb6` names RDCore at the version our release pins.

## What changes

- **`profile-catalog` (modified):** the closed manifest vocabulary gains `suites`. Each entry names a package id, an
  exact version and a folder inside the bundle holding that suite's signed manifest envelope. The assembler captures
  the envelope's bytes without interpreting them.
- **`first-start-offers` (new):** the non-blocking offer, each suite's reported state, the consent hand-off,
  remembered answers, offline and recovery starts, the first grant's revocation check, and activation after
  installation.
- **design.md:** the §8 reconciliation, the state model, the revocation decision, the runtime prerequisite, the
  mapping of RDCore's published release metadata onto the package format, and what RDCore would publish. It also
  names the two items held for the supervisor's security review.

The package-format change's two profiles requirements stay where they are (boundary agreed with the supervisor,
2026-12-14). Once the supervisor accepts this design, the supervisor ticks package-format's §8 task, citing it.

## Open, and not decided here

- **How the HexIDE for VB6 download comes to start in `vb6`.** That's #6396's recipe format, not this change.
  `brand.json` can name a default profile, but it refuses HexIDE's own id, because a build under that id shares
  HexIDE's settings, logs and recovery files (`IDE/HexIDE/IDE/DistributionDescriptor.cs:128-130`). The offer works
  for whichever profile the download starts in.

## Impact

Only design records change. No product code, tests, UI strings, packs, dependencies or changelog fragment are added,
and every task stays unticked. Implementation depends on #1208's install and acquisition slices, built on the
package format. The installer is not on main (checked 2026-12-14: no `.hexpkg` reader or package installer exists).
