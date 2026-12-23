#!/usr/bin/env bash
# Runs one test project under WSL from a copy of this working tree on WSL's own filesystem.
#
#   wsl -e bash scripts/test-linux.sh <project-dir> [dotnet test arguments...]
#   wsl -e bash scripts/test-linux.sh IDE/HexIDE.Runtime.Tests/
#   wsl -e bash scripts/test-linux.sh IDE/HexIDE.Tests/ -- --filter-class "*CodeEditorViewModelTests"
#
# Run it from the root of any checkout or worktree on the Windows drive. It copies the tree, without
# .git, bin, obj or artifacts, to ~/hexide-linux/<name>, where <name> is the checkout's folder name and
# a hash of its full path, so two worktrees never share a copy. Then it runs `dotnet test` there.
#
# WHY A COPY. Building on the /mnt/c mount itself works, but the mount is 9p, and under load a build
# writing its DLLs through it fails now and then with CS2012 "Read-only file system". A rerun alone
# passes, so it reads as a flaky test rather than a flaky filesystem. Two sessions hit it twice in one
# night on 2026-10-23. On WSL's own ext4 that write never crosses the mount.
#
# WHAT IS COPIED IS WHAT IS ON DISK, uncommitted edits included, byte for byte. A Windows checkout has
# core.autocrlf=true, so the copy has the CRLF files Windows CI checks out, as a run on /mnt/c did.
#
# The copy keeps its bin, obj and artifacts between runs, so the second run of a suite builds
# incrementally and the foreign language servers are fetched once per copy. Delete the folder to start
# clean. Each run removes the copies of checkouts that are gone, since nothing else does and each is up
# to 4 GB (#8050). No --artifacts-path is needed: the copy's bin and obj are its own, and the tree around them
# still holds IDE/ and LspServer/, which GrammarParityTests.RepoRoot() walks up to find.
set -euo pipefail

if [ $# -lt 1 ]; then
    sed -n '2,6p' "$0" >&2
    exit 2
fi
project=${1%/}
shift

source_root=$(cd "$(dirname "$0")/.." && pwd -P)

# Use CI's floors for full suites (#883). Filtered runs only promise to run at least one test;
# callers can supply an explicit floor for a known slice. Raise full-suite floors in build.yml.
add_test_floor() {
    local project=$1 key floor arg filtered=false explicit=false separator=false
    shift
    case "$project" in
        IDE/HexIDE.Runtime.Tests) key=RUNTIME ;;
        IDE/HexIDE.Tests) key=IDE ;;
        IDE/HexIDE.Integration.Tests) key=INTEGRATION ;;
        IDE/HexIDE.Runtime.Integration.Tests) key=RUNTIME_INTEGRATION ;;
        IDE/HexIDE.TwinBasic.Tests) key=TWINBASIC ;;
        LspServer/HexIDE.VbLspServer.Tests) key=LSP_SERVER ;;
        *) echo "test-linux.sh: no CI test floor for $project" >&2; return 2 ;;
    esac
    for arg in "$@"; do
        case "$arg" in
            --filter-*) filtered=true ;;
            --minimum-expected-tests|--minimum-expected-tests=*) explicit=true ;;
            --) separator=true ;;
        esac
    done
    test_args=("$@")
    if [ "$explicit" = true ]; then return; fi
    floor=$(sed -n "s/^  MIN_TESTS_${key}: *\([0-9][0-9]*\).*/\1/p" "$source_root/.github/workflows/build.yml")
    if [[ ! "$floor" =~ ^[1-9][0-9]*$ ]]; then
        echo "test-linux.sh: missing or invalid MIN_TESTS_$key in build.yml" >&2; return 2
    fi
    if [ "$filtered" = true ]; then floor=1; fi
    if [ "$separator" = false ]; then test_args+=(--); fi
    # Put runner options immediately after --, leaving all original arguments intact.
    local i
    for i in "${!test_args[@]}"; do
        if [ "${test_args[$i]}" = -- ]; then
            test_args=("${test_args[@]:0:i+1}" --minimum-expected-tests "$floor" "${test_args[@]:i+1}")
            break
        fi
    done
}
add_test_floor "$project" "$@"
case "$source_root" in
    /mnt/*) ;;
    *) echo "test-linux.sh: run it from a checkout on the Windows drive, not from $source_root" >&2; exit 2 ;;
esac
[ -d "$source_root/$project" ] || { echo "test-linux.sh: no project directory $project under $source_root" >&2; exit 2; }

copy_name() { printf '%s-%s\n' "${1##*/}" "$(printf '%s' "$1" | sha256sum | cut -c1-8)"; }

# remove_if_old <copies folder> <copy>: deletes the copy if its checkout is gone, and prints its size in KB. It fails, and
# leaves the copy, whenever it can't tell. A subshell, so the lock goes when it returns.
remove_if_old() (
    name=${2##*/} record=$1/.sources/${2##*/} source=
    exec 8>> "$record" && flock --nonblock 8 || exit 1
    [ ! -e "$2/.git" ] || exit 1                        # a copy has none, so this is somebody's checkout
    read -r source < "$record" || true
    if [ -n "$source" ]; then
        [ "$(copy_name "$source")" = "$name" ] || exit 1
        [[ "$source" =~ ^(/mnt/[^/]+)/. ]] && mountpoint -q "${BASH_REMATCH[1]}" || exit 1
        # Gone, and not only out of reach: any other answer keeps the copy.
        error=$(LC_ALL=C stat -- "$source" 2>&1 >/dev/null) || true
        [[ "$error" = *': No such file or directory' ]] || exit 1
    else
        # Made before copies were recorded, so it goes by age: nothing in it has changed for three days.
        [ -f "$2/scripts/test-linux.sh" ] && [ -d "$2/IDE/HexIDE.Runtime" ] || exit 1
        recent=$(find "$2" -cmin -4320 -print -quit) && [ -z "$recent" ] || exit 1
    fi
    size=$(du -sk -- "$2" | cut -f1)
    # The lock covers a run. This covers anything else in there: a shell, a build server, an open file, a mount. It comes
    # last, since measuring a copy takes a while.
    used=$(findmnt --list --noheadings --output TARGET) || exit 1
    used+=$( { find /proc -mindepth 2 -maxdepth 3 -path '/proc/[0-9]*' -type l -printf '%l\n'
               cat /proc/[0-9]*/maps; cat /proc/[0-9]*/cmdline | tr '\0' '\n'; } 2>/dev/null || true)
    [[ "$used" != *"$2"* ]] || exit 1
    rm -rf --one-file-system -- "$2" && : > "$record" && echo "$size"
)

# remove_old_copies <copies folder>. This run's own copy is safe, since it holds that copy's lock. find follows no link,
# the folder itself included.
remove_old_copies() {
    local copies=$1 dir size removed=0 freed=0 found
    mapfile -d '' found < <(find "$copies" -mindepth 1 -maxdepth 1 -regextype posix-extended -type d -regex '.*-[0-9a-f]{8}' -print0)
    for dir in "${found[@]}"; do
        size=$(remove_if_old "$copies" "$dir") || continue
        removed=$((removed + 1)); freed=$((freed + size))
    done
    if [ "$removed" -gt 0 ]; then
        echo "test-linux.sh: removed $removed old $([ "$removed" = 1 ] && echo copy || echo copies) from $copies," \
             "freeing $(numfmt --from-unit=1024 --to=si --suffix=B "$freed")" >&2
    fi
}

home=$(cd "${HOME:?}" && pwd -P)
copies=${home%/}/hexide-linux
name=$(copy_name "$source_root")
copy=$copies/$name
# .sources/<copy's name> holds the path of the copy's checkout. It's beside the copies, where rsync and the checkout's own
# files can't reach it. It's the copy's lock too: this run and all it starts hold it shared, and a copy is deleted only
# by a run that holds it alone. Its record is then emptied, not deleted, since another run may be waiting on it.
mkdir -p "$copies/.sources"
exec 9>> "$copies/.sources/$name"
flock --shared 9
[ "$(<"$copies/.sources/$name")" = "$source_root" ] || printf '%s\n' "$source_root" > "$copies/.sources/$name"
mkdir -p "$copy"
remove_old_copies "$copies" || echo "test-linux.sh: couldn't clear old copies" >&2

# --delete removes what the checkout no longer has; the excluded directories are left alone on both
# sides, so the copy's own build output survives.
rsync -a --delete \
    --exclude=.git --exclude=bin/ --exclude=obj/ --exclude=/artifacts/ --exclude=.vs/ --exclude=node_modules/ \
    "$source_root/" "$copy/"

echo "test-linux.sh: $source_root -> $copy" >&2
cd "$copy/$project"
# A compiler server or MSBuild node started in a read-only sandbox can serve later builds by the
# same user, but cannot write their output (#4133). Exports also reach probes built by the tests.
export UseSharedCompilation=false
export MSBUILDDISABLENODEREUSE=1
exec dotnet test --project "$(basename "$project").csproj" "${test_args[@]}"
