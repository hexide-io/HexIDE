# Add-in packer

## hexide-pack: the packer that asks

`hexide-pack` (`IDE/HexIDE.AddinPacker.Interactive`) takes the same commands and options as this packer. On a
terminal, it asks for any required option you leave out, and then the optional ones, with Enter to skip. It checks
each answer as you give it, shows the whole command, and asks before running it. With no command it offers the list.
It hands the finished command line to this packer's own dispatch, `PackerCli.Run`, so there is one signing path.

From the 2026-11-30 release on, each release has it as a download, `hexide-pack-<platform>.zip` for Windows and
`.tar.gz` elsewhere, for Windows, Linux and macOS on x64 and Arm64 (#5317). It's a single program with .NET inside it,
beside HexIDE's licence and the notices for what it bundles. From source:

```sh
dotnet run --project IDE/HexIDE.AddinPacker.Interactive/ -- pack
```

- **It asks only on a terminal, outside CI.** `--no-input` turns asking off. Anywhere else, a missing option fails at
  once, every missing option is listed, and the message says why it didn't ask.
- **A complete command runs straight away,** without asking anything.
- **It refuses a folder for private keys inside a git clone,** the development chain's included. Run
  `HexIDE.AddinPacker genkeys` directly to put the development chain where a clone expects it. A home folder that is
  itself a git work tree, as some dotfiles setups are, counts as a clone. Choose a folder on another drive, such as
  removable media, or one outside the work tree.
- **It refuses some command lines this packer accepts:**
  - an option it doesn't know, which `pack` and `sign-revocations` ignore;
  - a single-valued option given twice, where those two take the first value. `sign-publisher`, `verify-revocations`
    and `genkeys-release` refuse both, as hexide-pack does;
  - a blank value, which `pack` takes for `--description` and `--author`.

Spectre.Console, which draws the prompts, is a package of `hexide-pack` only. This project takes no packages, because
the release's signing job runs it next to the first-party key.

## Packing themes and keymaps

`pack-package` makes a package (`.hexpkg`) of themes and keymaps (#1208). A package of either kind runs no code.

```sh
pack-package --src <dir> (--theme <file> | --keymap <file>)... --id <id> --title <name> --version <version>
             --min-hexide-version <version> --out <file.hexpkg>
             [--trust <dir> [--key <file>]] [--description <text>]
```

- **`--theme` and `--keymap`** name files inside `--src`, and each can be given more than once. A file keeps its path under
  `--src`, and its name without the extension becomes its id in the package.
- **Without `--trust`, the package is unsigned,** and its `--id` begins with `local.`. No publisher can be issued that
  namespace. With `--trust`, the id is under a namespace issued to you.
- **What it writes passes the checks HexIDE makes on a package's archive, manifest and signature.** It's made in memory and
  read back by them. If they refuse it, the packer says why and writes nothing. It doesn't read a theme or a keymap itself, so
  try yours in HexIDE first.
- **It never replaces a file,** and it refuses to pack a private key.
- **The same files make the same package** on the same kind of system, apart from the signature.

## Requesting a publisher record

`request-publisher` makes a publisher's signed request for a record (#5321), and `verify-request` checks one. TRUST.md
says how a publisher uses them.

```sh
request-publisher --publisher-id <id> --display-name <name> --github <handle> --fingerprint-url <https url>
                  (--new-key <dir> | --key <file>) --out <dir> [--namespaces <a.,b.>] [--previous-key <file>]
verify-request --request <dir> [--ledger <dir>] [--github <handle>] [--root <file>]
               [--revocations <json> --revocations-sig <sig>]
```

- **The request is `request.json`, one canonical line of ASCII.** The maintainer approves its SHA-256, so
  `verify-request` refuses any other form of the same content: whitespace, reordered or repeated fields, a byte-order
  mark, or an unknown field.
- **Every signature covers `hexide-publisher-request-v1` and a newline, then the request's bytes.** So a request signature
  can never pass for a manifest's or a record's, nor theirs for a request's.
- **A rotation is signed twice,** with the new key in `request.sig` and the key it replaces in `request.prev.sig`. Both
  sign the same bytes, which hold the id and both keys, so the old key's signature can't be lifted onto another request.
- **`--ledger <dir>`** is a folder of issued records, `<id>/publisher.json` each. With it, `verify-request` refuses an id,
  key or namespace another publisher already holds. Namespaces count as held when one is inside the other, ignoring
  case. A rotation must replace the key the ledger holds for its id. An entry that doesn't parse refuses.
- **`--github <handle>`** is the account that submitted the request. It must match the request's own, ignoring case.
- **`--root <file>`** chain-verifies every ledger record, live and retired. It also checks each record's stored request:
  it must be signed under the record's key, with the record's id and, byte for byte, the record's key. An entry that
  doesn't verify refuses.
- **`--revocations <json> --revocations-sig <sig>`** is the signed revocation list, verified against `--root`. A rotation
  of a revoked publisher id is refused, and so is a request whose key the list names.
- **It treats a request as hostile.** It refuses a request file over 16 KiB, or a link, before reading it. Every line it
  prints starts with its own words, so a request can't forge a line of a workflow's log.
- **Exit codes:**
  - **0:** verified.
  - **2:** refused.
  - **3:** verified, but something only a person can settle:
    - a rotation checked without the ledger or the revocation list;
    - a rotation whose ledger entry has no stored request, or a different handle or `fingerprintUrl`;
    - a rotation away from a key the revocation list names, whose signature then proves nothing;
    - a revocation list more than 7 days old.
  - **1:** a usage or I/O error.

  Only 0 is a pass.

## Issuing a publisher record

`issue-publisher` turns an approved request into a signed record (#5322), offline, on the machine with the intermediate
key. It treats the request as hostile there too.

- **It runs every `verify-request` check again,** with the ledger, the root and the revocation list. A rotation needs the
  list. It signs only a request whose check exits 0, and whose SHA-256 equals `--approved-sha256`.
- **It shows the record and asks for the publisher id to be typed back,** compared ordinally. Input that isn't a
  terminal is refused, with no way around it.
- **It writes the ledger entry first,** `<ledger>/<id>/`: the four chain files, the request with its signatures, and
  `receipt.md`. A rotation first moves the live files to `<ledger>/<id>/retired/<n>/`, where `<n>` is 1, 2, 3 and so on
  with no gaps. So a record that was signed is always one the ledger holds.
- **Then it writes `--out`,** the same files and `hexide-root.pub`. `--out` can't be inside `--ledger`. If `--out` can't
  be written, the record is still in the ledger, and the error says where to copy it from.
- **It verifies both written chains** against the root.
- **`receipt.md`** gives the fingerprints, and puts what the request said in a fenced block, so GitHub can't render it as
  links or HTML.

The ledger is `HexIDE.Publishers`' `publishers/` folder; committing it publishes the record.

**After exit 3, a person decides.** There is no flag that skips the check. If you're satisfied, issue the record by
hand with `sign-publisher`, then add its ledger entry by hand in the same layout: the four chain files, and the request
with its signatures, `request.json`, `request.sig` and, for a rotation, `request.prev.sig`. For a rotation, move the
live files to `retired/<n>/` first. Without the stored request, the next rotation for that id is exit 3 again.

## Release key generation

`genkeys-release` is separate from `genkeys <outDir>`, which retains its development defaults.
All four output directories must be separate and must not contain one another. The command resolves symbolic links and junctions when checking overlap, refuses
existing destination files, reserves every file before writing, and removes its new files on failure.
Before it finishes, it reads back every file it wrote (#6225). Each private key must sign something its public key
verifies, `hexide-firstparty.pub` must be the key `publisher.json` names, and both records' signatures must verify.
Each record must also hold the ids, names and namespaces asked for, since a record that came out wrong still verifies.
If any check fails, it removes what it wrote and says which file was wrong.
It prints the root, intermediate and publisher public-key fingerprints, never private key material.
Private-key folders get default file permissions; keep them on removable media.

```sh
dotnet run --project IDE/HexIDE.AddinPacker/ -- genkeys-release \
  --root-out signing/root --intermediate-out signing/intermediate \
  --firstparty-out signing/firstparty --public-out signing/public \
  --intermediate-id hexide-marketplace --intermediate-name "HexIDE Marketplace" \
  --firstparty-id com.hexide.firstparty --firstparty-name "HexIDE (First-Party)" \
  --firstparty-namespaces vb.
```

```text
HexIDE.AddinPacker.exe genkeys-release --root-out signing/root --intermediate-out signing/intermediate --firstparty-out signing/firstparty --public-out signing/public --intermediate-id hexide-marketplace --intermediate-name "HexIDE Marketplace" --firstparty-id com.hexide.firstparty --firstparty-name "HexIDE (First-Party)" --firstparty-namespaces vb.
```

`--firstparty-namespaces` is optional. It lists the namespaces the first-party record issues, comma-separated, which bind a
first-party add-in's language-server message and command prefixes, as `sign-publisher --namespaces` does for a publisher's.
`vb.` is for the Basic provider's language server once it's an add-in (#4109). They're settled when the record is made:
changing them later means re-signing it with the intermediate key, offline. `genkeys-release` refuses an option it doesn't
know, or one given twice, before writing anything (#5891).

The three private directories contain only `root.key`, `intermediate.key` and `firstparty.key`,
respectively. `--public-out` contains `hexide-root.pub`, `hexide-firstparty.pub`,
`intermediate.json/.sig` and `publisher.json/.sig`. To pack with them, give `pack --trust` a folder holding
`hexide-root.pub` and the four JSON/signature records, and `pack --key` the `firstparty.key` file, or copy those five
beside `firstparty.key` and leave out `--key`. `pack` writes `hexide-root.pub` into each package as `root.pub`, and
refuses one that didn't sign the intermediate (#5316). Root and intermediate private keys are not inputs to `pack`.

Ids follow the grammar in [TRUST.md](../../TRUST.md). Display names must be non-empty, already
trimmed, at most 128 characters, and contain no control, Unicode format, line-separator or
paragraph-separator characters. The same rule applies to `sign-publisher`.

## Self-contained Windows publish

From the repository root:

```sh
dotnet publish IDE/HexIDE.AddinPacker/ -c Release -r win-x64 --self-contained \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:DebugType=None -p:DebugSymbols=false -o artifacts/addin-packer-win-x64
```

`artifacts/addin-packer-win-x64/HexIDE.AddinPacker.exe` includes the .NET runtime. It accepts the
same commands without a `dotnet` prefix. No CI artifact is added by this command. A publisher wants hexide-pack's
download instead; this packer ships in no download, the IDE's included (#5571).

## Building it in your own release workflow

Where hexide-pack's download will do, use that: it's one file, and nothing below concerns you.

To build this packer yourself, you don't need the whole repository. These are all the paths it takes, here as a step for
GitHub Actions. Put a commit that you've looked at in place of `<commit>`, by its full hash:

```yaml
- uses: actions/checkout@v7
  with:
    repository: hexide-io/HexIDE
    ref: <commit>
    path: hexide
    persist-credentials: false
    sparse-checkout-cone-mode: false
    sparse-checkout: |
      /global.json
      /NuGet.Config
      /Directory.Packages.props
      /IDE/Directory.Build.props
      /IDE/HexIDE.Core/
      /IDE/HexIDE.AddinPacker/
      /IDE/Shared/
- run: dotnet build IDE/HexIDE.AddinPacker/HexIDE.AddinPacker.csproj -c Release -o ../packer
  working-directory: hexide
```

Then `dotnet packer/HexIDE.AddinPacker.dll pack` takes the options above. The build needs the .NET SDK that `global.json`
names.

- **The list belongs to the commit.** When you move to another one, compare it with the list in that commit's README. The
  changelog says when it changes.
- **HexIDE's tests build the packer from exactly these paths,** and sign a package with it, so the list can't fall behind.

## Root rotation checklist

- `signing/public/hexide-root.pub` → `IDE/HexIDE/Addins/Trust/hexide-root.pub`
- `signing/public/hexide-firstparty.pub` → `IDE/HexIDE/Addins/Trust/hexide-firstparty.pub`
- `dotnet run --project IDE/HexIDE.AddinPacker/ -- sign-revocations --in IDE/HexIDE/Addins/Trust/revocations.json --root-key signing/root/root.key --out signing/revocations`
- `HexIDE.AddinPacker.exe sign-revocations --in IDE/HexIDE/Addins/Trust/revocations.json --root-key signing/root/root.key --out signing/revocations`
- `signing/revocations/revocations.json` → `IDE/HexIDE/Addins/Trust/revocations.json`
- `signing/revocations/revocations.sig` → `IDE/HexIDE/Addins/Trust/revocations.sig`
- `dotnet run --project IDE/HexIDE.AddinPacker/ -- verify-revocations --json IDE/HexIDE/Addins/Trust/revocations.json --sig IDE/HexIDE/Addins/Trust/revocations.sig --root IDE/HexIDE/Addins/Trust/hexide-root.pub`, after the copy and on the committed files, since the check is on the bytes the build embeds
- publish the same two files at `https://hexide.io/revocations.json` and `.sig`, and set `REVOCATIONS_MUST_VERIFY` to 1 in `.github/workflows/publish.yml`
- `signing/public/hexide-root.pub` → `IDE/HexIDE.AddinPacker/firstparty/hexide-root.pub`
- `signing/public/hexide-firstparty.pub` → `IDE/HexIDE.AddinPacker/firstparty/hexide-firstparty.pub`
- `signing/public/intermediate.json` → `IDE/HexIDE.AddinPacker/firstparty/intermediate.json`
- `signing/public/intermediate.sig` → `IDE/HexIDE.AddinPacker/firstparty/intermediate.sig`
- `signing/public/publisher.json` → `IDE/HexIDE.AddinPacker/firstparty/publisher.json`
- `signing/public/publisher.sig` → `IDE/HexIDE.AddinPacker/firstparty/publisher.sig`
- `signing/firstparty/firstparty.key` → `HEXIDE_FIRSTPARTY_KEY` in the `addin-signing` environment, not the repository's secrets.
  Only `publish.yml`'s `sign-addins` job reads it, and that job builds nothing. `build.yml` packs with a throwaway chain it
  generates and deletes in each run (#4740). What remains trusted with the key is the packer binary, built in a job of its
  own whose build-time code is only the SDK's and HexIDE.Core's one analyzer package.
- `IDE/HexIDE.AddinPacker/firstparty/README.md`
- `TRUST.md` — `HexIDE root`, `First-party publisher` SHA-256 fingerprints

`pack` refuses a key that isn't the one its trust folder's `publisher.json` names, whether `--key` gives it or it is the
trust folder's `firstparty.key` (#5318), before it writes anything,
and the error gives both fingerprints. So a release whose `HEXIDE_FIRSTPARTY_KEY` and committed records come from different
chains fails at packing instead of shipping first-party add-ins that HexIDE refuses. A Desktop build fails the same way
when `firstparty/` holds a key left over from an earlier chain: remove it, or get the current key (#4109).
`CommittedFirstPartyChainTests` checks that the records chain to the embedded root and first-party key, and that both
copies of each public key agree.

## Checking a revocation list

`verify-revocations --json <file> --sig <file> --root <public key>` needs no private key. It reads the list as the IDE's
revocation store does: the JSON's exact bytes, the signature's text trimmed, then the JSON parsed. It exits 0 when the
list would be accepted, 2 when it wouldn't, and 1 for a usage or file error. A list re-saved with other line endings no
longer verifies, so check the bytes that ship, not a copy.

`.github/workflows/publish.yml` runs it against hexide.io's list on every release, and a list that doesn't verify fails
the release. `REVOCATIONS_MUST_VERIFY: 0` in that workflow makes it a warning instead.

**What a list names.** `revoked` holds four sets: `manifestHashes` (builds), `publisherIds`, `intermediateIds` and
`keyFingerprints`. A key fingerprint is the SHA-256 one TRUST.md and **Trust details** show: 64 hex digits, with case and
spaces ignored. HexIDE skips fields it doesn't know and never reads `schema`, so a new field leaves older versions
updating; they just don't apply it. Always write the first three sets, empty or not, and give a new kind of entry a field
of its own: HexIDE refuses a list that lacks one of them, or whose entries it can't match.

**A list HexIDE would refuse is never signed.** HexIDE takes a list wholly or not at all, so that a mistake in a new list
can't undo a revocation an earlier one made. `sign-revocations` refuses one, before it reads the root key, when:
- it doesn't parse, or a set is missing, null or given twice;
- its `issuedUtc` isn't a time, so it couldn't be told from an older list;
- an entry could never match: an id HexIDE wouldn't accept, a build hash that isn't 64 hex digits, or a key fingerprint
  that isn't;
- its `issuedUtc` is more than a day ahead of this computer's clock, so check the clock if it's refused wrongly;
- it is over 4 MiB, the most HexIDE will fetch;
- it has a field this packer doesn't know, such as a misspelt set.

`verify-revocations` fails such a list, with exit 2, even when its signature verifies. It lets a field it doesn't know
pass, as HexIDE does.

**Change `issuedUtc` whenever the list changes.** HexIDE takes only a newer list, and reports a failed check for a list
that has the same time but different entries, or an older time than the one it holds.

## An add-in's id

`pack --id` takes one to four parts separated by dots, such as `com.acme.tools`, at most 100 characters in all. Each part:
- starts with a letter, and holds only `a` to `z` in lower case, `0` to `9` and `-`;
- is at most 40 characters;
- isn't a name Windows keeps for a device, such as `con` or `com1`.

`pack` refuses any other id before it reads a key or writes a file, and says which part is wrong. Choose the id with care, because
what HexIDE remembers about an add-in, such as the launch a project starts with, is kept under it.

## The package format number

`pack` writes `schema` into `addin.json`: the package format number, `AddinManifest.CurrentSchema`. Every release from
v0.3.0 checks it before any trust check, so a HexIDE given a package whose number is newer than it knows refuses it as
incompatible, naming the schema it requires and the one the build supports, rather than as untrusted.

**Raise it whenever an older HexIDE would refuse or misread a package from the new packer:** a new file beside the
payload, a record field an older verifier must act on, or a change to how a field is read. A field an older verifier can
skip doesn't need it, since verifiers ignore manifest fields they don't know. Don't predict a product version for this:
`--min-hexide-version` is a publisher's own floor, for an API their add-in needs.

`PackageFormatTests` pins the files `pack` writes beside the payload and each record's fields against the number, so a
change to the format fails there until someone decides (#5897). #5316 added `root.pub` without raising the number, and
v0.7.0 refused the new packages as untrusted.

**It is 3 from the v1 root (#4109).** A package signed under v1 can't verify under an older build's root, so the
number rose with it: v0.3.0 and later say the add-in needs a newer HexIDE instead of calling it untrusted.

## Replacing package output

`pack --out` accepts a new or empty directory, or an unchanged package signed with the supplied trust directory's
`firstparty.key`. It checks the signed manifest, every payload hash, the supplied trust-chain bytes,
and the exact inventory before replacement. Added files, extra directories, edits, and symbolic links
in the output (or the output itself being a link) cause refusal. Links above the output folder are allowed.
A refusal names the path, explains whether it is linked or not unchanged tool output, confirms nothing
was changed, and asks you to choose another folder or move this one aside.
Choose a fresh path or explicitly move an unrelated/edited folder aside; changing keys or trust files
also needs a fresh output path.

Packing happens in a unique sibling first, so a failed build leaves the previous package in place.
After a successful installation, the unchanged earlier package is deleted. If the installation rename
fails, the previous output is restored from its unique sibling before the error is reported.

Cleanup after a successful installation is best-effort: if it cannot remove the old package's temporary
container, `pack` prints that container's path on stderr and succeeds. The container has no root manifest,
so the IDE ignores it. It can be removed manually once no longer needed.
