#!/usr/bin/env bash
# check-tree-hygiene.sh — the guards that used to run only at copy-in time.
#
# HISTORY, because it explains the design. This repository used to be produced by a
# script in a separate private repository: it exported that tree, pruned the internal
# parts, and linted the result. Every check below lived in that script, so the rule was
# "a mistake is caught on its way out". Development now happens here directly, there is
# no copy-in, and that whole gate went with it. These are the checks that still make
# sense when the tree IS the deliverable, ported so they run on every push instead.
#
# Fails (exit 1) on: a private key git would currently let you commit, build artefacts and
# editor backups in the tree, dangling relative links in Markdown, machine-specific absolute
# paths, C# code that writes to a fixed absolute path, personal-identity references, a
# third-party project named outside the places we agreed it may be, and unresolved
# merge-conflict markers, xUnit assertions in test sources, C0 and C1 controls in content,
# bidirectional controls (in content and in file names), a file git reads as binary that isn't a
# binary format, a doc or spec cited by line number, and a tracked file an ignore rule matches.
# Warns (exit 0) on: key material .gitignore already covers, clone roots under a Windows
# Repos directory, the upstream-attribution mention, and ignored source outside build output.
# Exits 2 when git cannot read the tree or the link scan cannot create its temp file.
#
# THE GENERAL SCANS SEE UNTRACKED FILES, and that is load-bearing rather than tidy. Git's own
# listings see only TRACKED files, so a brand-new file is invisible until it is staged --
# which means running this before `git add`, exactly as the instructions say to, returns a
# false green. That has already let a forbidden third-party name reach CI twice.
#
# THREE mechanisms, and the third is the one worth knowing about. The content scans get it
# from `git grep --untracked`. The build-artefact and Markdown scans get it from `tree_files`
# below, because `git ls-files` needs asking twice; both of those honour .gitignore, so build
# output and artifacts/ stay out of scope. The private-key FILENAME scan uses `key_candidates`
# instead, which deliberately does NOT honour .gitignore -- the note above it says why.
#
# Both listings are NUL-delimited, which is not decoration. `git ls-files` C-quotes any path
# holding a byte above 0x7F: an accented name comes back as a QUOTED, backslash-escaped string,
# so the trailing quote defeats any extension regex anchored on `$` and the file is never seen.
# All three scans converted here were blind to one until `-z` went in end to end. This comment
# stays deliberately ASCII, because a scanner's own note about non-ASCII names is the last place
# an encoding accident should be able to hide.
#
# THREE SCANS USED PLAIN `git ls-files` AND THE PARAGRAPH ABOVE CLAIMED OTHERWISE -- the
# private-key FILENAME scan, the build-artefact scan and the dangling-link scan (#437). CI
# never noticed, and could not: everything is tracked by the time a runner checks out. The
# run that was lying is the local pre-push one, which is the only one that happens before
# bytes leave the machine, and they leave it towards a public repository. A DER or PKCS#12
# key carries no `PRIVATE KEY` text, so the filename scan is the only thing that would ever
# have seen it.
#
# Run from anywhere; it operates on the working tree, tracked and untracked alike.
set -uo pipefail
cd "$(dirname "$0")/.." || exit 2

# This script and its sibling necessarily CONTAIN the very strings they search for — a
# literal "PRIVATE KEY", a Windows user path, the third-party names. Excluding both from
# the *content* scans is what stops them flagging themselves. They stay inside the
# *filename* scans below, so a stray key or binary dropped in scripts/ is still caught.
EXCLUDE=( ':!scripts/check-tree-hygiene.sh' ':!scripts/check-licences.sh' )
PATH_EXCLUDE=( "${EXCLUDE[@]}" ':!scripts/fixtures/tree-hygiene/**' )
#
# Path fixture data under scripts/fixtures/tree-hygiene/ is excluded only from path scans:
# the selftest copies each into an isolated repository under a scanned name.
# `check-tree-hygiene.selftest.sh` is deliberately ABSENT from that list, though it plants every
# kind of material scanned for below. It assembles each forbidden literal at run time
# (`printf 'twin%s' BASIC` and friends) precisely so it need not be excluded: excusing it would
# exempt the one file most likely to grow a real path or a real key by accident.

# Every file in the working tree, tracked or not, minus anything .gitignore excludes. This is
# what `git grep --untracked` already does for the content scans; `git ls-files` needs both
# --cached and --others to answer the same question, and defaults to the first alone.
tree_files() { git ls-files --cached --others --exclude-standard -z -- "$@"; }
# The bytes no file name should hold, matched as BYTES under the C locale (#7353): C0 controls and DEL, C1 controls
# (UTF-8 C2 80 to C2 9F), and the bidirectional controls (E2 80 AA to E2 80 AE, E2 81 A6 to E2 81 A9). Not a (*UTF)
# pattern: GNU grep 3.12, the one CI's Ubuntu has, stops a `-zP '(*UTF)...'` scan at the first name that isn't valid
# UTF-8 ("internal PCRE error: -8", exit 2), so every later name went unread and the check passed.
UNSAFE_NAME_BYTES=$'[\x01-\x1f\x7f]|\xc2[\x80-\x9f]|\xe2\x80[\xaa-\xae]|\xe2\x81[\xa6-\xa9]'
# A whole name of well-formed UTF-8, by RFC 3629's byte ranges: no overlong form, surrogate or value past U+10FFFF.
VALID_UTF8_NAME=$'^([\x01-\x7f]|[\xc2-\xdf][\x80-\xbf]|\xe0[\xa0-\xbf][\x80-\xbf]|[\xe1-\xec\xee\xef][\x80-\xbf][\x80-\xbf]|\xed[\x80-\x9f][\x80-\xbf]|\xf0[\x90-\xbf][\x80-\xbf][\x80-\xbf]|[\xf1-\xf3][\x80-\xbf][\x80-\xbf][\x80-\xbf]|\xf4[\x80-\x8f][\x80-\xbf][\x80-\xbf])*$'
# A file name as a report may print it. A name holding one of those bytes, or not valid UTF-8, is printed escaped,
# every byte outside printable ASCII spelled out under the C locale, so it can't rewrite the line that reports it.
# Any other name, an accented one included, is printed as it is. Asked NUL-delimited, so a line break counts.
shown_name() {
  if printf '%s\0' "$1" | LC_ALL=C grep -qzaE "$UNSAFE_NAME_BYTES" \
    || ! printf '%s\0' "$1" | LC_ALL=C grep -qzaE "$VALID_UTF8_NAME"; then
    LC_ALL=C printf '%q' "$1"
  else
    printf '%s' "$1"
  fi
}

# Everything tree_files sees, PLUS files .gitignore excludes, minus the trees where build output
# and downloaded dependencies live. Only the key scan uses it: for every other check an ignored
# file is genuinely out of scope. The exclusions belong to THIS scan rather than being inherited
# from anywhere -- dropping --exclude-standard un-hides every build output and the whole of
# artifacts/, which on a built tree is thousands of files to walk for somewhere a key has no
# reason to be. The bare `bin/**` and `obj/**` are not redundant with the `**/` pair: a pathspec
# `**/bin/**` requires a segment in front, so a repository-ROOT bin/ would otherwise be walked.
#
# One exclusion is not written here and is worth knowing: `git ls-files --others` does not descend
# into a nested git repository, so everything under `.claude/worktrees/*` is invisible to this scan.
# Each of those is its own checkout and runs its own guard, so that is tolerable rather than chosen.
key_candidates() {
  git ls-files --cached --others -z -- . \
    ':!:**/bin/**' ':!:**/obj/**' ':!:bin/**' ':!:obj/**' ':!:artifacts/**' ':!:**/node_modules/**'
}

# PREFLIGHT: can git read this tree at all? Every scan below asks git, through `< <(git ...)` or
# `tree_files`, and `set -o pipefail` does not reach inside a process substitution. So a git that cannot
# read the repository gives every scan an empty list, and the script used to end in
# "check-tree-hygiene: OK" having looked at nothing (#533). The known case is a Windows `git worktree`
# run under WSL: its `.git` file holds a Windows path that WSL's git cannot follow. A guard that fails
# open is the failure this script exists to prevent, so it refuses to run instead: exit 2, as for a
# script that could not start, and never 0.
if [ "$(git rev-parse --is-inside-work-tree 2>/dev/null)" != "true" ]; then
  echo "check-tree-hygiene: CANNOT RUN — git cannot read a work tree at $(pwd)."
  echo "  Every scan asks git, so carrying on would report OK having looked at nothing."
  echo "  A Windows git worktree under WSL is the known cause; run it from Git Bash there."
  exit 2
fi
# The same failure one step later: git answers, but lists nothing. A real tree always holds this script.
if [ -z "$(tree_files | head -c 1)" ]; then
  echo "check-tree-hygiene: CANNOT RUN — git lists no files in the work tree at $(pwd)."
  echo "  This script is itself in the tree, so an empty listing means git is not seeing it."
  exit 2
fi

# COUNTED, not a flag, and the count is printed. A scan whose `note` runs in a subshell -- one
# `cmd | while read` where a `< <(cmd)` was -- still prints its line and then loses the increment, so the
# guard reports the problem and exits 0. Nothing in the output distinguishes that from a scan with nothing
# to say, which is why the total goes in the summary: it is the one number a selftest can pin, and it is
# how a lost note, a deleted scan and a genuinely clean tree stop looking alike.
fails=0
warn=0
note() { printf '  \xE2\x9C\x97 %s\n' "$1"; fails=$((fails + 1)); }
warned() { printf '  \xE2\x9A\xA0 %s\n' "$1"; warn=$((warn + 1)); }

echo "check-tree-hygiene: scanning the working tree…"

# 1. Private key material — by extension, and by PEM block content.
# TWO listings here, because .gitignore is half the problem. `*.key` (.gitignore:417) and
# `*.pfx` (:242) are ignored, so a real key is invisible to ANY listing that honours it --
# including `git grep --untracked`, which means the PEM content scan below is blind to one
# too. `.pem` and `.p12` are not ignored, so the same check sees those and misses the two
# extensions it most needs. Scanning ignored files as well is the only way to close that.
#
# But it cannot simply fail on them: the add-in packer gates on a real
# IDE/HexIDE.AddinPacker/firstparty/firstparty.key being present (HexIDE.Desktop.csproj:113,117),
# so a maintainer holding the dev key would fail this on every run and learn to ignore it --
# which is how a guard stops being read. An ignored key WARNS and a committable one FAILS.
# The split is exactly "is git currently the only thing standing between this and a push".
while IFS= read -r -d '' f; do
  [ -z "$f" ] && continue
  if git check-ignore -q -- "$f" 2>/dev/null; then
    warned "private key material on disk, gitignored so not committable as things stand: $f"
  else
    note "private key file: $f"
  fi
done < <(key_candidates | grep -zEi '\.(key|pem|pfx|p12)$')

while IFS= read -r hit; do
  [ -n "$hit" ] && note "PEM private-key block: $hit"
done < <(git grep --untracked -lI 'PRIVATE KEY' -- . "${EXCLUDE[@]}")

# 2. Build artefacts and editor backups anywhere in the tree. A binary in a public repository
#    is a thing people are right to distrust: they cannot diff it and cannot tell what is in it.
#    The message says "in the tree" rather than "committed" because since #437 most hits are
#    NOT committed -- catching one before `git add` is the whole point -- and a guard that
#    misdescribes what it found is the defect this change exists to fix.
while IFS= read -r -d '' f; do
  [ -n "$f" ] && note "build artefact / backup in the tree: $(shown_name "$f")"
done < <(tree_files | grep -zEi '\.(exe|dll|pdb|bak)$')

# 3. Machine-specific absolute paths. A path from the author's own disk is both useless
#    to a reader and a small identity leak.
while IFS= read -r hit; do
  [ -n "$hit" ] && note "machine-specific absolute path: $hit"
done < <(git grep --untracked -nIiE '[c-z]:[\\/]+users[\\/]+|[c-z]%3a/users/' -- . "${PATH_EXCLUDE[@]}")

# Clone roots are a portability problem rather than necessarily an identity leak. Warn for
# the conventional Windows Repos directory; do not flag all absolute paths, since installed
# tool paths (notably Program Files) are useful documentation. Other clone locations are not inferred.
while IFS= read -r hit; do
  [ -n "$hit" ] && warned "machine-specific clone root: $hit"
done < <(git grep --untracked -nIiE '[c-z]:[\\/]+repos[\\/]+' -- . "${PATH_EXCLUDE[@]}")

# 3b. C# code that writes to a fixed absolute path. A test once wrote its debug output to a folder that
#     existed on one developer's disk, and CI caught it only because that folder was missing on the runners. A
#     test that creates the folder first, or writes somewhere every runner has, passes CI and writes outside the
#     build. So this looks for the shape of the mistake, not for anyone's folder names: a file-writing call whose
#     first argument is a rooted literal, Windows (`C:\`, `C:/`, or C#'s escaped `C:\\`) or POSIX (`/tmp/...`).
#     A rooted path that code only passes around, such as a VB6 path in an InlineData, is not a write and is left
#     alone, and so is prose. File.Copy, Move and Replace are matched on their first argument, the source, so a
#     rooted path read there is reported too, which ties the code to one disk just as much. A path built in a
#     variable first is not seen: this is a backstop, not a proof. -E is pinned, so a local grep.patternType
#     cannot change what the pattern means.
WRITE_TO_ROOTED='(File\.(WriteAll(Text|Bytes|Lines)|AppendAll(Text|Lines)|AppendText|CreateText|Create|Copy|Move|Replace|OpenWrite)(Async)?|Directory\.(CreateDirectory|Move)|new +(System\.IO\.)?(StreamWriter|FileStream))\( *[$@]{0,2}"([A-Za-z]:[\\/]|/)'
while IFS= read -r hit; do
  [ -n "$hit" ] && note "fixed absolute path in a call that writes files, which ties the code to one machine's disk (use Path.GetTempPath() instead): $hit"
done < <(git grep --untracked -nIE "$WRITE_TO_ROOTED" -- '*.cs' "${EXCLUDE[@]}")

# 4. Personal-identity references. The pattern is supplied from outside the repository
#    and is deliberately NOT written here: a literal in this file would publish the exact
#    string the check exists to find, which is the opposite of the point. CI passes it in
#    from a repository secret; set HEXIDE_IDENTITY_PATTERN (an extended-regex) locally to
#    run it by hand. Unset, the check announces that it did not run rather than passing
#    silently — a guard that quietly does nothing is worse than no guard, because it
#    still reads green.
#
#    Matched CASE-INSENSITIVELY, so write the pattern in plain lower case. Encoding case
#    by hand as [Mm][Aa]... is easy to get subtly wrong, and getting it wrong fails open:
#    an all-caps copyright header or a generated file would slip past a pattern that only
#    anticipated title case. Keep the pattern to the distinctive parts — a surname and an
#    employer, not a first name, which collides with unrelated third-party authors in
#    THIRD-PARTY-NOTICES.md and trains everyone to ignore the check.
#    Armed and finding nothing, it says so too. Otherwise the one case this check exists
#    for — it ran, and the tree is clean — prints nothing at all, which is byte-identical
#    to the check having been deleted. The SKIPPED line was added so a scan that did not
#    run could not read as a pass; without this line the reader has to notice an ABSENT
#    line to tell the two apart, which is the same trap one level down.
if [ -n "${HEXIDE_IDENTITY_PATTERN:-}" ]; then
  identity_hits=0
  while IFS= read -r hit; do
    if [ -n "$hit" ]; then
      note "personal-identity reference: $hit"
      identity_hits=$((identity_hits + 1))
    fi
  done < <(git grep --untracked -nIiE "$HEXIDE_IDENTITY_PATTERN" -- . "${EXCLUDE[@]}")
  if [ "$identity_hits" -eq 0 ]; then
    printf '  \xE2\x9C\x93 identity scan clean\n'
  fi
else
  printf '  \xE2\x97\x8B identity scan SKIPPED (HEXIDE_IDENTITY_PATTERN not set)\n'
fi

# 5. Dangling relative links in Markdown. Resolve each link target for real, rather than
#    assuming a prefix is broken — most of them resolve, and the few that do not are
#    exactly what this is for. Titles and angle brackets are Markdown syntax, not part of the path.
links="$(mktemp)" || { echo "check-tree-hygiene: cannot create a temp file; refusing to report a pass." >&2; exit 2; }
trap 'rm -f "$links"' EXIT
while IFS= read -r -d '' md; do
  dir="$(dirname "$md")"
  grep -oE '\]\([^)]+\)' "$md" 2>/dev/null | sed 's/^](//;s/)$//' |
    sed 's/^<\([^>]*\)>.*$/\1/;t;s/[[:space:]]\{1,\}"[^"]*"[[:space:]]*$//' | while IFS= read -r target; do
    case "$target" in http://*|https://*|\#*|mailto:*|"") continue;; esac
    target="${target%%#*}"
    [ -z "$target" ] && continue
    # Decode once, after removing the fragment: %23 belongs to a filename, not an anchor.
    encoded="$target"
    target=""
    while [[ "$encoded" =~ ^([^%]*)%([[:xdigit:]]{2})(.*)$ ]]; do
      printf -v byte '%b' "\\x${BASH_REMATCH[2]}"
      target+="${BASH_REMATCH[1]}$byte"
      encoded="${BASH_REMATCH[3]}"
    done
    target+="$encoded"
    if [ ! -e "$dir/$target" ] && [ ! -e "$target" ]; then
      printf '%s->%s\n' "$md" "$target"
    fi
  done
done < <(tree_files '*.md') > "$links"
while IFS= read -r hit; do
  [ -n "$hit" ] && note "dangling relative link: $hit"
done < "$links"

# 6. Third-party naming. The rule: this repository never asserts anything about another
#    project's PLANS — no "X will be the backend", no "X's lane". Describing the
#    replaceable-backend seam generically is the default, because filling that blank in
#    is theirs to agree to, not ours to assume. No grep can check that rule; a reviewer does.
#
#    twinBASIC and RDCore may be named anywhere, with attribution (Jen, 2026-10-26, #2071).
#    HexIDE integrates with both, and a per-file list of where each might appear produced a
#    decision card for every new file that configures or documents an integration. The
#    attribution is the README's, beside Microsoft's, and this check fails if it goes missing,
#    since it is the condition the names are allowed on.
#
#    Every other project is still named a file at a time, where the decision was genuinely
#    about that project and has already happened:
#      * attribution — the Battleship demo derives from an MIT project and credits its
#        author; the LSP test README records why GPL-derived test inputs were not carried
#        over. Removing either would be a licence and honesty problem.
#      * licence provenance — vb6-grammar-fixes records which GPLv3 grammar is quarantined
#        and why; lsp-parity-matrix is the record of replacing the server built on it.
#        Naming the grammar is what makes the clean-room claim checkable.
#      * interop fixtures — spring-tide and dap-adapter-smoke record connections that have
#        been made and measured.
#    Anything else is a mention nobody decided on, so this fails closed and asks for a
#    decision. Adding a file here is a decision; a new mention inside a listed file still
#    deserves a read.
ALLOWED='^(IDE/HexIDE\.Runtime\.Tests/BattleshipChallenge\.cs|IDE/HexIDE\.Runtime/Interpreter/README\.md|LspServer/HexIDE\.VbLspServer\.Tests/README\.md|demo/battleship/README\.md|demo/spring-tide/README\.md|docs/vb6-grammar-fixes\.md|docs/lsp-parity-matrix\.md|docs/dap-adapter-smoke\.md)$'
while IFS= read -r f; do
  [ -n "$f" ] && note "third-party project named outside the agreed places: $f"
done < <(git grep --untracked -lIiE 'rubberduck' -- . "${EXCLUDE[@]}" | grep -vE "$ALLOWED")
if git grep --untracked -qIiE 'twinbasic|rdcore' -- . "${EXCLUDE[@]}" ':!README.md' \
   && ! grep -qF 'twinBASIC and RDCore are independent projects' README.md 2>/dev/null; then
  note "README.md has lost the twinBASIC and RDCore attribution that naming them anywhere depends on"
fi

# 7. Upstream attribution — expected, never a failure. Flagged only so a stale code
#    reference cannot hide among the legitimate licence mentions.
while IFS= read -r f; do
  [ -n "$f" ] && warned "AvaloniaVisualBasic mentioned (fine as upstream attribution; confirm it is not a stale code reference): $f"
done < <(git grep --untracked -lI 'AvaloniaVisualBasic' -- . "${EXCLUDE[@]}")

# 8. Unresolved merge-conflict markers. One reached main inside a Markdown file on 2026-09-22: a merge of
#    main into a branch reported two conflicts, one was resolved, and the squash carried the other in (#614).
#    CI and this script both passed it, because nothing here looked. The pattern is the opening and closing
#    markers WITH their trailing space. It never matches a bare `=======`, which is also a Markdown setext
#    heading underline and would fail every document that uses one.
while IFS= read -r hit; do
  [ -n "$hit" ] && note "unresolved merge-conflict marker: $hit"
done < <(git grep --untracked -nIE '^(<<<<<<<|>>>>>>>) ' -- . "${EXCLUDE[@]}")

# 9. Test assertions belong to AwesomeAssertions; xUnit supplies the framework and runner.
# Match every *.Tests project directory, including future projects and untracked C# files.
# The left boundary excludes Debug.Assert and identifiers ending in Assert; a capitalised
# member avoids VB6's legitimate Debug.Assert statements embedded in test input strings.
while IFS= read -r hit; do
  [ -n "$hit" ] && note "xUnit Assert API in test source (use AwesomeAssertions): $hit"
done < <(git grep --untracked -nIE '(^|[^.[:alnum:]_])Assert\.[[:upper:]][[:alnum:]_]*' -- ':(glob)**/*.Tests/**/*.cs')

# 10. C1 controls (U+0080–U+009F) in UTF-8 text indicate an encoding accident (#1312).
# Scan even the scripts excluded above; tests needing a control must spell it as an escape.
# Explicit UTF mode matches code points on Linux and Git for Windows alike (#1881).
# Windows git already uses UTF mode under C locale, where a byte pattern misses controls.
# Only the file and line are printed, as 10b and 10d do: the matched line would carry the control itself, and C1
# holds U+009B, which a terminal may take as the start of an escape sequence (#7408's review).
while IFS= read -r hit; do
  [ -n "$hit" ] && note "C1 control character: $hit"
done < <(LC_ALL=C git grep --untracked -nIP '(*UTF)[\x{80}-\x{9F}]' -- . | cut -d: -f1,2)

# 10b. Bidirectional controls: U+202A to U+202E and U+2066 to U+2069 reorder the text around them, so what a reader
#      sees, in an editor or a GitHub diff, is not what a compiler or a parser reads ("Trojan Source", #7338). One reached
#      a local commit on 2026-12-17 inside a security design, decoded from an escape by the tool that wrote the file.
#      Spell a control as an escape. The three files below hold them on purpose: the right-to-left pseudo-locale and the
#      tests of names that carry them. A new file that needs one is added here by name, in review.
#      Only the file and line are printed, never the line itself, so the report can't be reordered by what it reports.
while IFS= read -r hit; do
  [ -n "$hit" ] && note "bidirectional control character (spell it as an escape): $hit"
done < <(LC_ALL=C git grep --untracked -nIP '(*UTF)[\x{202A}-\x{202E}\x{2066}-\x{2069}]' -- . \
  ':(exclude)IDE/HexIDE/Localization/PseudoLocalizer.cs' ':(exclude)IDE/HexIDE.Tests/PseudoLocalizerTests.cs' \
  ':(exclude)IDE/HexIDE.Tests/Projects/SaveOutsideFolderTests.cs' | cut -d: -f1,2)

# 10d. C0 controls in text can be encoding or tool accidents, like the C1 controls in check 10.
#      Two U+0002 characters found in MISSING_FEATURES.md on 2026-12-18 had sat there since 2026-10-22 (#7408).
#      Tab (09), line feed (0A) and carriage return (0D) are ordinary text.
#      The locale sort tables list controls on purpose, and .ans files use escapes for ANSI art.
#      Keep the matching text out of the report. The temporary MISSING_FEATURES.md exclusion goes away with #7407.
while IFS= read -r hit; do
  [ -n "$hit" ] && note "C0 control character (spell it as an escape): $hit"
done < <(LC_ALL=C git grep --untracked -nIP '(*UTF)[\x{01}-\x{08}\x{0B}\x{0C}\x{0E}-\x{1F}]' -- . \
  ':(exclude)corpus/locale-sort/**' ':(exclude)*.ans' ':(exclude)docs/MISSING_FEATURES.md' | cut -d: -f1,2)

# 10e. A file git reads as binary, which 10, 10b and 10d never read (#7420). Their `git grep -I` skips any file git
#      judges binary: one NUL byte in its first 8,000 is enough, and so is a `binary` attribute. So a .cs or .md
#      holding a NUL passed all three whatever else it held, a Trojan Source line included, and a UTF-16 text file is
#      skipped the same way. This fails on every non-empty file git grep -I doesn't read, unless it's a binary format
#      by its lower-cased extension, or one of the named binary test files. A list of binary formats fails closed: a
#      new text extension is read by default, where a list of text extensions let .ctl, .tsv, .slnx, Makefile and
#      a capitalised .MD through (admin's review). It asks git itself, so it judges exactly as the content checks do.
#      On main at faf21f836, git grep -I skipped 99 files, all on these lists.
BINARY_EXTENSIONS=(png jpg gif bmp ico cur icns ttf ttc frx cfb twinproj twinpack doc docm xls xlsm xlsb pptm zip gz)
# SavePicture's expected outputs: pictures, named for what they were saved from. Folder and extension, matched
# exactly, so a subfolder of it is not exempt (admin's review of #7433).
BINARY_IN_FOLDER=('IDE/HexIDE.Runtime.Integration.Tests/TestData/SavePicture:out')
declare -A binary_extension=()
for ext in "${BINARY_EXTENSIONS[@]}"; do binary_extension[$ext]=1; done
is_binary_format() {
  local base="${1##*/}" ext= entry
  [[ "$base" == *.* ]] && ext="${base##*.}" && ext="${ext,,}"
  [ -n "$ext" ] && [ -n "${binary_extension[$ext]:-}" ] && return 0
  for entry in "${BINARY_IN_FOLDER[@]}"; do
    [[ "$1" == */* && "${1%/*}" == "${entry%:*}" && "$ext" == "${entry##*:}" ]] && return 0
  done
  return 1
}
# A tracked file an ignore rule matches is left to check 12, which fails on it: `git grep --untracked` doesn't read it
# either, so without this it would be reported twice.
while IFS= read -r -d '' f; do
  [ -s "$f" ] && ! is_binary_format "$f" && ! git check-ignore -q --no-index -- "$f" 2>/dev/null \
    && note "file git reads as binary, so checks 10, 10b and 10d skip it (a NUL byte, or a binary attribute?): $(shown_name "$f")"
done < <(LC_ALL=C comm -z -23 <(tree_files | LC_ALL=C sort -z) <(git grep --untracked -l -I -z -e '' | LC_ALL=C sort -z))

# 10c. The same characters in a file NAME, which 10 and 10b never read: a bidirectional control can make
#      `name-<U+202E>txt.exe` show as an .exe-looking text file, and a line break in a name splits any report that
#      prints it (#7353). Control characters (C0, DEL and C1) and bidirectional controls fail, and so does a name
#      that isn't valid UTF-8 at all, the encoding accident check 10 catches in content. No allowlist: nothing on
#      main has one. Names are printed escaped. A grep that can't match these bytes would pass every name in
#      silence, since a process substitution drops its exit status, so the patterns are proved first.
if ! printf 'a\xe2\x80\xaeb\0' | LC_ALL=C grep -qzaE "$UNSAFE_NAME_BYTES" \
  || ! printf 'caf\xe9\0' | LC_ALL=C grep -qzaEv "$VALID_UTF8_NAME" \
  || ! printf 'caf\xc3\xa9\0' | LC_ALL=C grep -qzaE "$VALID_UTF8_NAME"; then
  echo "check-tree-hygiene: CANNOT RUN — this grep can't match file names byte by byte (check 10c)."
  echo "  Carrying on would pass every file name having looked at none."
  exit 2
fi
while IFS= read -r -d '' f; do
  [ -n "$f" ] && note "control or bidirectional character in a file name: $(shown_name "$f")"
done < <(tree_files | LC_ALL=C grep -zaE "$UNSAFE_NAME_BYTES")
while IFS= read -r -d '' f; do
  [ -n "$f" ] && note "file name that isn't valid UTF-8: $(shown_name "$f")"
done < <(tree_files | LC_ALL=C grep -zaEv "$VALID_UTF8_NAME")

# 11. A doc or spec cited by line number. The line moves the next time anything above it changes, and the
#     citation goes on reading as an authority: docs/interpreter-gaps.md records about nineteen that pointed
#     past the end of the file (#3478). Cite a heading or a scenario, which survive an edit. A source file's
#     line stays legal, because an audit reports what it read at a commit. Records of past state aren't scanned.
capabilities="$(ls openspec/specs 2>/dev/null | paste -sd'|' -)"
while IFS= read -r hit; do
  [ -n "$hit" ] && note "doc or spec cited by line number (cite a heading or scenario): $hit"
done < <(git grep --untracked -nIE "[[:alnum:]_-]+\.md:[0-9]+|(^|[^[:alnum:]_/.-])(${capabilities:-no-specs-found}):[0-9]+" -- '*.md' \
  ':(exclude)CHANGELOG.md' ':(exclude)changelog.d/**' ':(exclude)openspec/changes/archive/**' ':(exclude)docs/archive/**' \
  ':(exclude)docs/vb6-fidelity-oracle.md' ':(exclude)docs/vb6-fidelity-oracle/**' ':(exclude)scripts/probes/**')

# 12. A tracked file matched by an ignore rule. The old NuGet rule matched the package-format spec
#     delta and would have dropped its new paths on archive (#7364). It also hid a new source file
#     from #7335's commit, which is the case 12b warns about.
#     Unlike the key scan, ask check-ignore to look past the index. Prefix with ./ so a filename
#     beginning with a colon is read as a path, and read the four verbose fields NUL-delimited.
while IFS= read -r -d '' f; do
  {
    IFS= read -r -d '' source
    IFS= read -r -d '' line
    IFS= read -r -d '' pattern
    IFS= read -r -d '' _
  } < <(printf './%s\0' "$f" | git check-ignore -v --no-index -z --stdin)
  note "tracked file matched by an ignore rule: $(shown_name "$f") (${source:+$source:$line:$pattern})"
done < <(git ls-files --cached --ignored --exclude-standard -z)

# 12b. An ignored source file would be left out of a commit. Warn because it may be local scratch.
#      On 2026-12-21, in a busy built Windows checkout at c25d0feef (#7507), the flat listing took 10.2 s
#      for 39,688 entries. The whole check took 40.2 s with no matches. --directory took 0.84 s for
#      134 entries. Only expand the ignored directories whose files we check.
scan_ignored_sources() {
  local f
  while IFS= read -r -d '' f; do
    case "/$f" in
      */bin/*|*/obj/*|*/artifacts/*|*/TestResults/*|*/node_modules/*|*/.vs/*) ;;
      */)
        # A flat listing can still return a nested Git repository as a directory.
        if [ "$1" = directories ]; then
          scan_ignored_sources files < <(git ls-files --others --ignored --exclude-standard -z -- ":(literal)$f")
        fi ;;
      *.cs|*.axaml|*.g4|*.csproj|*.props|*.targets|*.ps1|*.sh|*.py)
        warned "ignored source file (a commit would leave it out): $(shown_name "$f")" ;;
    esac
  done
}
scan_ignored_sources directories < <(git ls-files --others --ignored --exclude-standard --directory -z)

echo
if [ "$fails" -eq 0 ]; then
  # Tested as a number: `${warn:+...}` treated 0 as set, so a clean tree read "OK — 0 warning(s)".
  if [ "$warn" -gt 0 ]; then
    echo "check-tree-hygiene: OK — $warn warning(s), none blocking"
  else
    echo "check-tree-hygiene: OK"
  fi
  exit 0
fi
echo "check-tree-hygiene: FAILED — $fails item(s) above."
exit 1
