#!/usr/bin/env bash
# Does the hygiene guard actually see what it claims to, and refuse it as hard as it claims to?
#
# WHY THIS EXISTS. Three of the guard's scans listed tracked files only, while its own header said every
# scan saw untracked ones too (#437). CI could never have noticed: everything is tracked by the time a
# runner checks out, so those scans were exercised solely against the case they already handled. The run
# that was wrong is the local pre-push one, which is the only one that happens before bytes leave the
# machine.
#
# A guard whose failure mode is a FALSE GREEN cannot be verified by watching it pass. It has to be handed
# something bad and observed catching it. So this plants a probe for every scan and every branch within a
# scan, runs the guard for real, and fails if any goes unreported.
#
# FOUR PROPERTIES ARE PINNED, and each was added because a mutation slipped past without it.
#
#  1. THE RENDERED LINE, not the filename. Matching `planted.pem` anywhere in the output cannot tell FAIL
#     from WARN: flipping the guard so a COMMITTABLE private key merely warned left every check green.
#     Matching `X private key file: <path>` pins scan, severity and subject at once.
#
#  2. TRACKED FILES, not only untracked ones. Every probe here used to be untracked, so the `--cached` half
#     of both listings was never exercised -- and deleting it, which reads as removing the redundant half
#     of a pair in a change all about untracked files, makes a STAGED OR COMMITTED private key completely
#     invisible while this file still reports every assertion green. Run D stages probes into a THROWAWAY
#     INDEX (`GIT_INDEX_FILE`), so the repository's real index is never touched and an interrupted run
#     cannot leave anything staged.
#
#  3. THE FAILURE COUNT. A scan whose `note` runs in a subshell still prints its line and loses the
#     increment, so the guard reports a problem and exits 0. Only an exact count catches that, and it
#     catches a deleted scan in the same assertion.
#
#  4. THIS FILE'S OWN INTEGRITY. Deleting the catch-all branch from `seen()` makes every assertion pass
#     vacuously; `[ "$status" ]` instead of `[ "$status" -eq 1 ]` is always true. So the assertions are
#     counted and the total is itself asserted.
#
# FOUR RUNS, in this order, because each earns the next:
#   A. the tree as it stands          -- must pass, or nothing below means anything
#   B. only material that should WARN -- must still pass, with the warnings named
#   C. one probe per scan and branch  -- every one reported, and the run must fail
#   D. the same probes, but STAGED    -- the index half of both listings
#
# The guard is invoked from a SUBDIRECTORY every time. It begins by cd-ing to the repository root, and
# without that line every listing is silently limited to wherever it was started from; run from the root,
# a deleted cd is a no-op and nothing here would notice.
#
# Each run is a full guard invocation and the guard is not fast (the Markdown link scan dominates). Run B
# is the price of pinning "a maintainer holding the dev signing key still gets a green" -- the ergonomic
# the warn/fail split exists for, and one nothing else would notice the loss of.
set -uo pipefail
cd "$(dirname "$0")/.." || exit 2

GUARD="scripts/check-tree-hygiene.sh"
FROM="IDE"          # any tracked subdirectory; the guard must cd out of it by itself
PROBE=".hygiene-selftest"
DOC_PROBE="docs/zz-selftest-probe.md"
SCRIPT_PROBE="scripts/check-selftest-probe.sh"
ROOT_PROBE="zz-selftest-probe.md"
# These live outside our scratch directory. Never overwrite or clean up somebody else's file.
for probe in "$DOC_PROBE" "$SCRIPT_PROBE" "$ROOT_PROBE"; do
  if [ -e "$probe" ] || [ -L "$probe" ]; then
    echo "check-tree-hygiene.selftest: refusing to overwrite $probe"
    exit 2
  fi
done
failures=0
checks=0

# Bump these when adding or removing an assertion or a probe. They are not bookkeeping: an assertion that
# stops running, and a scan that stops reporting, are both invisible without them.
#
# Staging `planted.key` and `planted.pfx` moves them from the warn branch to the fail branch, because
# git has stopped standing between them and a push. Scan 12 (#7364) also fails on both keys and on the
# staged .user probe once they are tracked, since an ignore rule matches all three.
EXPECTED_CHECKS=180
FAILURES_UNTRACKED=29   # #2071 let twinBASIC and RDCore be named anywhere (23 to 21); the two line-number probes (#3478) made it 23 again, #7338's bidirectional probe 24, #7353's name probe 26, and #7408's C0 probe 27, and #7420's two NUL probes 29
FAILURES_STAGED=34

# Built rather than written, so the comparison is against the same bytes the guard emits and this file
# needs no particular encoding to survive.
FAILMARK="$(printf '\xE2\x9C\x97')"
WARNMARK="$(printf '\xE2\x9A\xA0')"

# A name git C-quotes in its default listing ("caf\303\251.pem"), which is how an accented private key
# stayed invisible to all three converted scans until they went NUL-delimited.
ACCENTED="caf$(printf '\xC3\xA9')"
# A name holding U+202E, which shows `zz-exe.txt` where git and the filesystem hold `zz-<U+202E>txt.exe` (#7353).
BIDI_NAME="zz-$(printf '\xE2\x80\xAE')txt.exe"
# A name that isn't valid UTF-8 (a lone E9), sorted before BIDI_NAME. GNU grep 3.12 stopped a (*UTF) scan at it,
# so the bidi name after it went unread (#7353). Only a filesystem that keeps raw bytes holds it: Linux does, and
# Windows maps the byte to another character, so there it is a valid name and nothing is expected of it.
INVALID_NAME="zz-a-caf$(printf '\xe9').txt"

# Every forbidden literal below is ASSEMBLED AT RUN TIME. This file is deliberately NOT in the guard's
# EXCLUDE list -- it is the one file most likely to grow a real path or a real key by accident, so it stays
# under the content scans, which means it must not contain what it plants.
PEM_RSA="$(printf -- '-----BEGIN RSA PRIVATE %s-----' KEY)"
PEM_PKCS8="$(printf -- '-----BEGIN PRIVATE %s-----' KEY)"
MACHINE_PATH="$(printf 'C:\\%s\\somebody\\notes.txt' Users)"
# For 3b: the write it must refuse, spelt the two ways C# spells a Windows path (forward slashes, as the
# original incident did, and escaped backslashes, which a pattern allowing exactly one separator once missed),
# and two it must leave alone: a VB6 path a test only passes around, and the same write quoted in prose.
FIXED_WRITE="$(printf 'System.IO.File.WriteAll%s("D:/scratch/err.txt", text);' Text)"
FIXED_WRITE_ESCAPED="$(printf 'using var log = new Stream%s("E:%sout%slog.txt");' Writer '\\' '\\')"
ROOTED_INPUT="$(printf '[InlineData(@"C:\\%s\\Ledger\\Project1.vbp")]' Projects)"
DOC_WRITE="$(printf 'Never write `File.WriteAll%s("D:/scratch/err.txt", text)` in a test.' Text)"
NOTE_3B="fixed absolute path in a call that writes files, which ties the code to one machine's disk (use Path.GetTempPath() instead)"
NEIGHBOUR_A="$(printf 'twin%s' BASIC)"
NEIGHBOUR_B="$(printf 'RD%s' Core)"
NEIGHBOUR_C="$(printf 'Rubber%s' Duck)"
UPSTREAM="$(printf 'Avalonia%s' VisualBasic)"
# Deliberately UPPER CASE in the file while the pattern below is lower case: the identity scan greps -i,
# and losing that one letter is a single-character edit.
IDENTITY="zzselftest$(printf '%s' persona)"
IDENTITY_IN_FILE="ZZSELFTEST$(printf '%s' PERSONA)"
# A pattern that matches nothing, for the armed-and-clean case. Split for the same reason the names above
# are: written whole, it would sit in this file and the armed scan would find it here, so the run that must
# come back clean would come back with one hit -- against the selftest itself.
NO_IDENTITY="zzno$(printf '%s' match)$(printf '%s' here)"
# Conflict markers, built rather than written: at the start of a line in THIS file they would be a real hit
# against the selftest itself. SEVEN of each, as git writes them, and the setext underline is the one
# character the scan must never take for a marker: a bare run of '=' is also how Markdown underlines a heading.
MARK_OURS="$(printf '<%.0s' 1 2 3 4 5 6 7) HEAD"
MARK_THEIRS="$(printf '>%.0s' 1 2 3 4 5 6 7) upstream/main"
MARK_SPLIT="$(printf '=%.0s' 1 2 3 4 5 6 7)"

# A private copy of the index, so staging a probe cannot touch the repository's own. Nothing here ever
# runs `git add` against the real index, which means an interrupted run leaves no staged files behind.
STAGED_INDEX="$(mktemp -t hygiene-selftest-index.XXXXXX)"

cleanup() { rm -rf "${PROBE:?}"; rm -f "$DOC_PROBE" "$SCRIPT_PROBE" "$ROOT_PROBE" "$STAGED_INDEX"; }
trap cleanup EXIT
trap 'cleanup; exit 130' INT TERM
rm -rf "${PROBE:?}"

ok()  { printf '  \xE2\x9C\x93 %s\n' "$1"; checks=$((checks + 1)); }
bad() { printf '  \xE2\x9C\x97 %s\n' "$1"; checks=$((checks + 1)); failures=$((failures + 1)); }

output=""
status=0

# $1 = identity pattern (empty to leave the scan unarmed), $2 = index file (empty for the real one).
run_guard() {
  # Emulate Git for Windows' UTF-mode PCRE2 even under Linux's C locale (#1881).
  # Force the mode for C/D, leaving A/B native to catch Linux continuation-byte hits.
  if [ "${1:-}" = "$IDENTITY" ]; then
    git() {
      local arg utf_next=0
      local -a args=()
      for arg in "$@"; do
        if [ "$utf_next" -eq 1 ]; then
          case "$arg" in '(*UTF)'*) ;; *) arg="(*UTF)$arg";; esac
          utf_next=0
        fi
        args+=("$arg")
        [ "$arg" = "-nIP" ] && utf_next=1
      done
      command git "${args[@]}"
    }
    export -f git
  fi
  if [ -n "${2:-}" ]; then
    output="$(cd "$FROM" && GIT_INDEX_FILE="$2" HEXIDE_IDENTITY_PATTERN="${1:-}" bash "../$GUARD" 2>&1)"
  else
    output="$(cd "$FROM" && HEXIDE_IDENTITY_PATTERN="${1:-}" bash "../$GUARD" 2>&1)"
  fi
  status=$?
  unset -f git
}

seen()   { case "$output" in *"$2"*) ok "$1";; *) bad "$1 - nothing in the guard's output matched: $2";; esac; }
absent() { case "$output" in *"$2"*) bad "$1 - but the output contains: $2";; *) ok "$1";; esac; }
exited() { if [ "$status" -eq "$2" ]; then ok "$1"; else bad "$1 - exit was $status, wanted $2"; fi; }

# Everything in this file is only as trustworthy as those three lines, and each is one edit away from
# passing unconditionally: delete the catch-all branch from `seen`, or write `[ "$status" ]` for
# `[ "$status" -eq 1 ]`, and every assertion below reports success whatever the guard did. Counting the
# assertions does not catch either, and the reason is worth stating -- on a green run nothing was going to
# fail, so a helper that has lost its ability to report a failure behaves identically to one that has not.
#
# The only way to know a helper still works is to hand it a failure and watch it record one. Their output
# is discarded so the planted failures cannot be mistaken for real ones; only the verdict is printed.
harness_self_check() {
  local before=$failures saved_checks=$checks after_seen after_exited
  output="a line that the needle below cannot possibly match"
  status=0

  seen   "planted" "THIS NEEDLE IS DELIBERATELY ABSENT" >/dev/null
  after_seen=$failures
  exited "planted" 1 >/dev/null                      # status is 0, so this must be recorded as a failure
  after_exited=$failures

  failures=$before
  checks=$saved_checks
  if [ "$after_seen" -eq $((before + 1)) ] && [ "$after_exited" -eq $((before + 2)) ]; then
    ok "the assertion helpers still report a failure when handed one"
  else
    bad "the assertion helpers did NOT report a planted failure, so every check below would be meaningless"
  fi
}

# Every probe the C and D runs need. Called twice; the D run stages some of them afterwards.
plant() {
  mkdir -p "$PROBE"
  printf 'A note about %s.\n' "$NEIGHBOUR_C" > "$DOC_PROBE"
  printf '# see %s\n' "$MACHINE_PATH" > "$SCRIPT_PROBE"
  printf '# planted\n\nSee [nothing](./no-such-file.md).\n' > "$ROOT_PROBE"
  printf 'not a real key\n'                                 > "$PROBE/planted.pem"   # 1a committable
  printf 'not a real key\n'                                 > "$PROBE/planted.key"   # 1a gitignored
  printf 'not a real key\n'                                 > "$PROBE/planted.p12"   # 1a committable
  printf 'not a real key\n'                                 > "$PROBE/planted.pfx"   # 1a gitignored
  printf 'not a real key\n'                                 > "$PROBE/UPPER.PEM"     # 1a case-insensitive
  printf '%s\nnot a real key\n' "$PEM_RSA"                  > "$PROBE/secret.txt"    # 1b PEM, algorithm named
  printf '%s\nnot a real key\n' "$PEM_PKCS8"                > "$PROBE/secret8.txt"   # 1b PEM, PKCS#8
  printf 'MZ not a real binary\n'                           > "$PROBE/planted.exe"   # 2
  printf 'see %s\n' "$MACHINE_PATH"                         > "$PROBE/paths.md"      # 3
  printf '%s\n' "$FIXED_WRITE"                              > "$PROBE/scratch.cs"    # 3b, as the incident spelt it
  printf '%s\n' "$FIXED_WRITE_ESCAPED"                      > "$PROBE/escaped.cs"    # 3b, escaped backslashes
  printf '%s\n' "$ROOTED_INPUT"                             > "$PROBE/fixture.cs"    # 3b must pass: not a write
  printf '%s\n' "$DOC_WRITE"                                > "$PROBE/advice.md"     # 3b must pass: prose
  printf '%s\n' "$IDENTITY_IN_FILE"                         > "$PROBE/identity.md"   # 4
  printf '# planted\n\nSee [nothing](./no-such-file.md).\n' > "$PROBE/planted.md"    # 5
  printf 'A note about %s.\n' "$NEIGHBOUR_A"                > "$PROBE/neighbour1.md" # 6, one per alternative
  printf 'A note about %s.\n' "$NEIGHBOUR_B"                > "$PROBE/neighbour2.md"
  printf 'A note about %s.\n' "$NEIGHBOUR_C"                > "$PROBE/neighbour3.md"
  printf '%s\nours\n%s\ntheirs\n%s\n' "$MARK_OURS" "$MARK_SPLIT" "$MARK_THEIRS" > "$PROBE/conflict.md" # 8

  printf '\xFF\xC2\x80\xC2\x94\xC2\x9F\n'                > "$PROBE/c1.txt"       # 10, both ends, mojibake control, invalid UTF-8
  printf 'c0-probe-text\x02after\n'                      > "$PROBE/c0.txt"       # 10d
  printf 'nul-probe-text \xE2\x80\xAE hidden\x00tail\n'      > "$PROBE/zero-byte.md"       # 10e: a bidi control 10b can't see past the NUL
  printf 'no-ext-probe \xE2\x80\xAE x\x00y\n'          > "$PROBE/NO-EXTENSION"   # 10e: no extension, as a Makefile has
  printf '\x89PNG\x00\x00\n'                            > "$PROBE/picture.png"    # 10e: a binary format, which passes
  printf '\x89PNG\x00\x00\n'                            > "$PROBE/UPPER-CASE.PNG" # 10e: the extension is lower-cased (a name of its own: Windows folds case)
  printf 'bidi-probe-text \xE2\x80\xAE reversed \xE2\x81\xA6 isolated\n' > "$PROBE/bidi.txt"     # 10b, U+202E and U+2066 on one line
  printf 'See docs/guide.md:12 for this.\nAs interpreter-core:40-42 says.\n' > "$PROBE/line-cite.md" # 11, a file and a capability

  # The three converted scans again, under a name git C-quotes. Each was blind to this until `-z`.
  printf 'not a real key\n'                                 > "$PROBE/$ACCENTED.pem"
  printf 'MZ not a real binary\n'                           > "$PROBE/$ACCENTED.exe"
  printf 'MZ not a real binary\n'                           > "$PROBE/$BIDI_NAME"  # 2 and 10c
  printf 'not valid UTF-8 by name\n'                      > "$PROBE/$INVALID_NAME" # 10c, where held
  # Whether git lists the name's raw bytes, asked by fixed string so it doesn't lean on the pattern under test.
  if git ls-files -oz -- "$PROBE" | LC_ALL=C grep -qzaF "$PROBE/$INVALID_NAME"; then INVALID_HELD=1; else INVALID_HELD=0; fi
  printf '# planted\n\nSee [nothing](./no-such-file.md).\n' > "$PROBE/$ACCENTED.md"
}

# The rendered line each probe must produce. Shared by runs C and D so the two cannot drift apart.
#   $1 = how many failures the summary must count
#   $2 = what the two GITIGNORED key extensions must do: "warn" untracked, "fail" once staged
assert_every_scan_reported() {
  local ignored_key ignored_pfx verdict
  if [ "$2" = "warn" ]; then
    verdict="WARNS"
    ignored_key="$WARNMARK private key material on disk, gitignored so not committable as things stand: $PROBE/planted.key"
    ignored_pfx="$WARNMARK private key material on disk, gitignored so not committable as things stand: $PROBE/planted.pfx"
  else
    verdict="FAILS"
    ignored_key="$FAILMARK private key file: $PROBE/planted.key"
    ignored_pfx="$FAILMARK private key file: $PROBE/planted.pfx"
  fi

  seen "1a. a committable key extension FAILS"       "$FAILMARK private key file: $PROBE/planted.pem"
  seen "1a. .p12 is in the extension list too"       "$FAILMARK private key file: $PROBE/planted.p12"
  seen "1a. the match is case-insensitive"           "$FAILMARK private key file: $PROBE/UPPER.PEM"
  seen "1a. a gitignored .key is seen, and $verdict" "$ignored_key"
  seen "1a. a gitignored .pfx is seen, and $verdict" "$ignored_pfx"
  seen "1b. a PEM block naming its algorithm FAILS"  "$FAILMARK PEM private-key block: $PROBE/secret.txt"
  seen "1b. a PKCS#8 block FAILS (no algorithm)"     "$FAILMARK PEM private-key block: $PROBE/secret8.txt"
  seen "2.  a build artefact FAILS"                  "$FAILMARK build artefact / backup in the tree: $PROBE/planted.exe"
  seen "3.  a machine-specific absolute path FAILS"  "$FAILMARK machine-specific absolute path: $PROBE/paths.md:1:"
  seen "3b. a write to a fixed absolute path FAILS"   "$FAILMARK $NOTE_3B: $PROBE/scratch.cs:1:"
  seen "3b. ...spelt with escaped backslashes too"    "$FAILMARK $NOTE_3B: $PROBE/escaped.cs:1:"
  absent "3b. ...but a rooted path nothing writes to passes" "$PROBE/fixture.cs"
  absent "3b. ...and so does the same write in prose"        "$PROBE/advice.md"
  seen "4.  an armed identity scan FAILS, any case"  "$FAILMARK personal-identity reference: $PROBE/identity.md:1:"
  seen "5.  a dangling link in Markdown FAILS"       "$FAILMARK dangling relative link: $PROBE/planted.md->./no-such-file.md"
  absent "6.  twinBASIC may be named anywhere"       "third-party project named outside the agreed places: $PROBE/neighbour1.md"
  absent "6.  ...and so may RDCore (#2071)"          "third-party project named outside the agreed places: $PROBE/neighbour2.md"
  seen "6.  any other project still FAILS"           "$FAILMARK third-party project named outside the agreed places: $PROBE/neighbour3.md"
  seen "8.  an opening conflict marker FAILS"        "$FAILMARK unresolved merge-conflict marker: $PROBE/conflict.md:1:"
  seen "8.  ...and so does the closing one"          "$FAILMARK unresolved merge-conflict marker: $PROBE/conflict.md:5:"
  seen "1a. ...and sees an accented filename"        "$FAILMARK private key file: $PROBE/$ACCENTED.pem"
  seen "2.  ...and sees an accented filename"        "$FAILMARK build artefact / backup in the tree: $PROBE/$ACCENTED.exe"
  seen "5.  ...and sees an accented filename"        "$FAILMARK dangling relative link: $PROBE/$ACCENTED.md->./no-such-file.md"

  seen "6.  a new doc still needs an explicit allow-list decision" "$FAILMARK third-party project named outside the agreed places: $DOC_PROBE"
  seen "3.  a new check script is still content-scanned" "$FAILMARK machine-specific absolute path: $SCRIPT_PROBE:1:"
  seen "5.  root-level Markdown links are checked too" "$FAILMARK dangling relative link: $ROOT_PROBE->./no-such-file.md"

  seen "10. C1 control characters FAIL"             "$FAILMARK C1 control character: $PROBE/c1.txt:1"
  seen "10b. bidirectional controls FAIL"         "$FAILMARK bidirectional control character (spell it as an escape): $PROBE/bidi.txt:1"
  absent "10b. ...naming the file and line, never printing the line" "bidi-probe-text"
  seen "10d. C0 control characters FAIL" "$FAILMARK C0 control character (spell it as an escape): $PROBE/c0.txt:1"
  absent "10d. ...naming the file and line, never printing the line" "c0-probe-text"
  seen "10e. a text file holding a NUL FAILS" "$FAILMARK file git reads as binary, so checks 10, 10b and 10d skip it (a NUL byte, or a binary attribute?): $PROBE/zero-byte.md"
  seen "10e. ...and so does one with no extension" "$FAILMARK file git reads as binary, so checks 10, 10b and 10d skip it (a NUL byte, or a binary attribute?): $PROBE/NO-EXTENSION"
  absent "10e. ...but a binary format passes" "$PROBE/picture.png"
  absent "10e. ...whatever the case of its extension" "$PROBE/UPPER-CASE.PNG"
  absent "10e. ...which 10b indeed skips, the hole 10e closes" "bidirectional control character (spell it as an escape): $PROBE/zero-byte.md"
  seen "10c. a bidirectional control in a file name FAILS" "$FAILMARK control or bidirectional character in a file name: \$'$PROBE/zz-\342\200\256txt.exe'"
  seen "2.  ...and an artefact's unsafe name is printed escaped" "$FAILMARK build artefact / backup in the tree: \$'$PROBE/zz-\342\200\256txt.exe'"
  absent "10c. ...and no report prints that name raw" "$BIDI_NAME"
  if [ "$INVALID_HELD" = 1 ]; then
    seen "10c. a name that isn't valid UTF-8 FAILS, and the bidi name after it is still read" \
      "$FAILMARK file name that isn't valid UTF-8: \$'$PROBE/zz-a-caf\351.txt'"
  else
    absent "10c. this filesystem holds no non-UTF-8 name, and nothing is reported for it" "zz-a-caf"
  fi
  seen "11. a doc cited by line number FAILS"        "$FAILMARK doc or spec cited by line number (cite a heading or scenario): $PROBE/line-cite.md:1:"
  seen "11. ...and so does a spec, by capability"    "$FAILMARK doc or spec cited by line number (cite a heading or scenario): $PROBE/line-cite.md:2:"

  # The count is what catches a `note` lost to a subshell: the line is still printed, the increment is not.
  seen "the summary counts every failure"            "check-tree-hygiene: FAILED"
  seen "...and the count is exactly $1"              " $1 item(s) above."
  exited "the guard exits 1 when something refusable is present" 1
}

echo "check-tree-hygiene.selftest: handing the guard things it must refuse..."
echo
echo "0. this file's own assertion helpers"
harness_self_check

echo
echo "A. the tree as it stands"

# THE RUN THAT MAKES THE REST MEAN ANYTHING, and it goes first so a dirty tree is diagnosed as a dirty tree
# rather than as a scatter of mysterious failures. A guard that refused every tree it was shown would
# satisfy every assertion below this one.
run_guard '' ''
if [ "$status" -eq 0 ]; then
  ok "a tree with no probes in it passes"
else
  bad "this tree does not pass the guard on its own, so nothing below could be attributed to a probe."
  printf '%s\n' "$output" | sed 's/^/      /'
  echo
  echo "check-tree-hygiene.selftest: ABORTED - clean the working tree, then re-run."
  exit 1
fi
# An unset identity pattern must announce itself. The guard's own note says a check that quietly does
# nothing is worse than no check, because it still reads green; this is that note, asserted.
seen "an unarmed identity scan says so rather than passing silently" "identity scan SKIPPED"
seen "a clean tree says so in as many words" "check-tree-hygiene: OK"

# The same argument one level down. Armed and finding nothing, the scan used to print nothing, which is the
# same empty space it would leave if it had been deleted -- and the SKIPPED line above cannot help, because
# its absence is what the reader would have to notice. So the clean pass is stated too, and asserted here
# with a pattern that matches nothing here.
run_guard "$NO_IDENTITY" ''
seen "an armed identity scan that finds nothing says so too" "identity scan clean"
absent "...and does not also claim it was skipped" "identity scan SKIPPED"
exited "...and the tree still passes" 0

# Back to the unarmed run, because the assertions below read the output of the run above them.
run_guard '' ''

echo
echo "B. only material that should WARN"

# The warn half of the split, which no assertion in a failing run can reach: once anything fails, the exit
# status is 1 whatever the key scan decided. A maintainer legitimately holds the dev signing key on disk
# (HexIDE.Desktop.csproj gates on it), so an IGNORED key must warn and still pass.
mkdir -p "$PROBE/bin" "$PROBE/Log" "$PROBE/obj" "$PROBE/scratch"
printf '%s\n' '/ignored.cs' '/scratch/' '/bin/' > "$PROBE/.gitignore"
printf '// source\n' > "$PROBE/ignored.cs"
printf '// source\n' > "$PROBE/scratch/source.cs"
printf '// generated\n' > "$PROBE/bin/generated.cs"
printf 'MZ not a real binary\n' > "$PROBE/bin/ignored.exe"
printf '# planted\n\nSee [nothing](./no-such-file.md).\n' > "$PROBE/bin/ignored.md"
# [Ll]og/ hides the source file. [Oo]bj/ hides the generated one.
printf '// source\n' > "$PROBE/Log/$ACCENTED.cs"
printf '// generated\n' > "$PROBE/obj/generated.cs"
printf 'not a real key\n' > "$PROBE/planted.key"
printf '# planted\n\nDerived from %s6, with thanks.\n' "$UPSTREAM" > "$PROBE/attribution.md"
# Valid punctuation has continuation bytes in the C1 range, but no C1 code points.
printf '\xE2\x80\x94 \xE2\x80\x9Cquotes\xE2\x80\x9D\n' > "$PROBE/punctuation.txt"
# A setext heading. Its underline is the bare middle marker of a conflict block, and it must not fail.
printf 'Planted heading\n%s\n\nText.\n' "$MARK_SPLIT" > "$PROBE/setext.md"
# What a line-number scan must leave alone: a scenario by name, a source file's line, and a port.
printf '%s\n' 'See the *Limits* scenario of interpreter-core, Foo.cs:12 and http://localhost:5123.' > "$PROBE/good-cite.md"

printf 'target\n' > "$PROBE/real.md"
printf 'target\n' > "$PROBE/real file.md"
printf '%s\n' '[plain](./real.md)' > "$PROBE/plain-link.md"
printf '%s\n' '[title](./real.md "Some Title")' > "$PROBE/titled-link.md"
printf '%s\n' '[angle](<./real file.md>)' > "$PROBE/angle-link.md"
printf '%s\n' '[escaped](./real%20file.md)' > "$PROBE/escaped-link.md"

run_guard '' ''
absent "5.  an existing plain destination passes" "$PROBE/plain-link.md->"
absent "5.  an existing destination with a title passes" "$PROBE/titled-link.md->"
absent "5.  an existing angle-bracket destination passes" "$PROBE/angle-link.md->"
absent "5.  an existing percent-escaped destination passes" "$PROBE/escaped-link.md->"
seen   "a gitignored key is seen and WARNS" "$WARNMARK private key material on disk, gitignored so not committable as things stand: $PROBE/planted.key"
seen   "the upstream attribution is seen and WARNS" "$WARNMARK $UPSTREAM mentioned"
absent "gitignored build output stays outside artefact and Markdown scans" "$PROBE/bin/"
seen   "12b. ignored source outside build output WARNS" "$WARNMARK ignored source file (a commit would leave it out): $PROBE/Log/$ACCENTED.cs"
absent "12b. ignored source under obj does not warn" "$PROBE/obj/generated.cs"
seen   "12b. an individually ignored source file WARNS" "$WARNMARK ignored source file (a commit would leave it out): $PROBE/ignored.cs"
seen   "12b. a source file inside an ignored directory WARNS" "$WARNMARK ignored source file (a commit would leave it out): $PROBE/scratch/source.cs"
absent "12b. ignored source under bin does not warn" "$PROBE/bin/generated.cs"
absent "nothing in a warn-only tree is reported as a failure" "$FAILMARK"
absent "a setext heading underline is not taken for a conflict marker" "unresolved merge-conflict marker"
absent "11. a scenario by name, a source line and a port all pass" "cited by line number"
seen   "the summary still says OK" "check-tree-hygiene: OK"
exited "a tree whose only findings are warnings still passes" 0

rm -rf "${PROBE:?}"

echo
echo "C. one probe per scan, untracked"

plant
run_guard "$IDENTITY" ''
assert_every_scan_reported "$((FAILURES_UNTRACKED + INVALID_HELD))" warn

echo
echo "D. the same probes, staged"

# The index half of both listings. `--cached` is what sees a key that has been `git add`ed -- one commit
# from the push this guard exists to gate -- and nothing above exercises it, because everything above is
# untracked. Staged into a private index, so the repository's own is untouched.
printf 'local settings\n' > "$PROBE/$ACCENTED.user"
cp "$(git rev-parse --git-path index)" "$STAGED_INDEX"
GIT_INDEX_FILE="$STAGED_INDEX" git add -f -- "$PROBE" "$DOC_PROBE" "$SCRIPT_PROBE" "$ROOT_PROBE" >/dev/null 2>&1

run_guard "$IDENTITY" "$STAGED_INDEX"
for probe in "$ACCENTED.user" planted.key planted.pfx; do
  pattern="*.${probe##*.}"
  rule_line="$(tr -d '\r' < .gitignore | grep -nFx -- "$pattern" | cut -d: -f1)"
  seen "12. a staged file matching $pattern FAILS" "$FAILMARK tracked file matched by an ignore rule: $PROBE/$probe (.gitignore:$rule_line:$pattern)"
done
# "fail", not "warn": the severity flip is the assertion. A gitignored key that has been staged is one
# commit from the push this guard gates, so it must stop warning and start failing -- which is also why
# check-ignore is asked WITHOUT --no-index, since that flag would ignore the index and keep it a warning.
assert_every_scan_reported "$((FAILURES_STAGED + INVALID_HELD))" fail

cleanup

echo
echo "E. a tree git cannot read"

# The preflight, which every run above passes through without exercising: in this repository git can always
# read the tree. So the guard is copied somewhere git cannot, and run there. GIT_CEILING_DIRECTORIES stops
# git searching upward from the copy, so a temp directory that happens to sit inside some other repository
# still reads as "not a repository" (#533).
UNREADABLE="$(mktemp -d -t hygiene-selftest-norepo.XXXXXX)"
mkdir -p "$UNREADABLE/plain/scripts" "$UNREADABLE/ignored/scripts" "$UNREADABLE/clean/scripts"
cp "$GUARD" "$UNREADABLE/plain/scripts/"
cp "$GUARD" "$UNREADABLE/ignored/scripts/"
cp "$GUARD" "$UNREADABLE/clean/scripts/"
ceiling="$UNREADABLE"

output="$(cd "$UNREADABLE/plain" && GIT_CEILING_DIRECTORIES="$ceiling" bash scripts/check-tree-hygiene.sh 2>&1)"
status=$?
exited "outside any repository, the guard refuses to run (exit 2)" 2
seen   "...and says git cannot read a work tree" "git cannot read a work tree"
absent "...and never claims the tree is clean" "check-tree-hygiene: OK"

# A repository whose .gitignore ignores everything, the guard included: git answers, and lists nothing.
( cd "$UNREADABLE/ignored" && git init -q . && printf '*\n' > .gitignore )
output="$(cd "$UNREADABLE/ignored" && GIT_CEILING_DIRECTORIES="$ceiling" bash scripts/check-tree-hygiene.sh 2>&1)"
status=$?
exited "a repository that lists no files is refused too (exit 2)" 2
seen   "...and says git lists no files" "git lists no files"
absent "...and never claims the tree is clean" "check-tree-hygiene: OK"
# And a tree with nothing to report at all: only the guard, which its own content scans exclude. This one
# is the only tree here with ZERO warnings -- the repository itself always carries the upstream
# attribution -- so it is the only place the warning count's zero case can be seen.
( cd "$UNREADABLE/clean" && git init -q . )
output="$(cd "$UNREADABLE/clean" && GIT_CEILING_DIRECTORIES="$ceiling" bash scripts/check-tree-hygiene.sh 2>&1)"
status=$?
seen   "a readable tree with nothing to report says OK" "check-tree-hygiene: OK"
absent "...and prints no warning count when there are none" "warning(s)"
echo
echo "F. a temp location that cannot hold a file"

# A regular file cannot hold a temp file, even when the selftest runs as root. Unlike chmod,
# this reliably denies creation on every host without changing permissions on a shared directory.
printf 'not a directory\n' > "$UNREADABLE/not-a-directory"
output="$(cd "$UNREADABLE/clean" && TMPDIR="$UNREADABLE/not-a-directory" GIT_CEILING_DIRECTORIES="$ceiling" bash scripts/check-tree-hygiene.sh 2>&1)"
status=$?
exited "when temp creation fails, the guard refuses to pass (exit 2)" 2
seen   "...and explains that it cannot create a temp file" "cannot create a temp file"
absent "...and never claims the tree is clean" "check-tree-hygiene: OK"
# Each path fixture runs alone: a finding in one cannot hide a miss in another. The fixture
# directory is excluded only from path scans in the real tree, and copied to a scanned name here.
echo
echo "G. path spellings, individually untracked and staged"
for fixture in scripts/fixtures/tree-hygiene/*/*.txt; do
  kind="$(basename "$(dirname "$fixture")")"
  cp "$fixture" "$UNREADABLE/clean/probe.txt"
  for tracked in untracked staged; do
    if [ "$tracked" = staged ]; then
      ( cd "$UNREADABLE/clean" && git add probe.txt )
    fi
    output="$(cd "$UNREADABLE/clean" && HEXIDE_IDENTITY_PATTERN= bash scripts/check-tree-hygiene.sh 2>&1)"
    status=$?
    case "$kind" in
      bad)
        exited "$fixture ($tracked) exits 1" 1
        seen "$fixture ($tracked) reports the path failure" "$FAILMARK machine-specific absolute path: probe.txt:1:"
        ;;
      warn)
        exited "$fixture ($tracked) exits 0" 0
        seen "$fixture ($tracked) reports the clone-root warning" "$WARNMARK machine-specific clone root: probe.txt:1:"
        ;;
      good)
        exited "$fixture ($tracked) exits 0" 0
        absent "$fixture ($tracked) has no path finding" "probe.txt:1:"
        ;;
    esac
  done
  ( cd "$UNREADABLE/clean" && git rm -q --cached probe.txt )
  rm "$UNREADABLE/clean/probe.txt"
done
rm -rf "${UNREADABLE:?}"

echo
# Without this, deleting the catch-all branch from seen() makes every assertion above pass vacuously and
# this file still prints its success banner.
if [ "$checks" -ne "$EXPECTED_CHECKS" ]; then
  echo "check-tree-hygiene.selftest: FAILED - ran $checks assertions, expected $EXPECTED_CHECKS."
  echo "      Either an assertion stopped running, or one was added without updating EXPECTED_CHECKS."
  exit 1
fi

if [ "$failures" -eq 0 ]; then
  echo "check-tree-hygiene.selftest: OK - $checks assertions passed."
  exit 0
fi

# Without this a CI failure reads "nothing matched: X private key file: ..." with nothing to diagnose from,
# which is a poor way to find out that git was not on PATH.
echo "check-tree-hygiene.selftest: FAILED - $failures of $checks check(s) above. Last guard run (exit $status):"
printf '%s\n' "$output" | sed 's/^/      /'
exit 1
