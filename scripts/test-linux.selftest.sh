#!/usr/bin/env bash
# Exercise the WSL runner's argument builder, then the whole runner on a small checkout, without starting .NET.
set -euo pipefail
cd "$(dirname "$0")/.."
source_root=$PWD
builder=$(sed -n '/^add_test_floor() {/,/^}/p' scripts/test-linux.sh)
eval "$builder"
runner=$(sed -n 's/^exec dotnet test /capture /p' scripts/test-linux.sh)
capture() { test_args=("$@"); }
build_arguments() {
    local project=$1
    shift
    if declare -F add_test_floor >/dev/null; then add_test_floor "$project" "$@" || return; fi
    eval "$runner"
}
fail=0
for setting in UseSharedCompilation=false MSBUILDDISABLENODEREUSE=1; do
    if ! grep -qx "export $setting" scripts/test-linux.sh; then
        echo "FAIL: runner must export $setting"; fail=$((fail + 1))
    else
        echo "ok: runner exports $setting"
    fi
done
check() {
    local expected=$1
    shift
    test_args=()
    if ! build_arguments "$@"; then
        echo "FAIL: $* (argument building failed)"; fail=$((fail + 1)); return
    fi
    expected="<--project><${1##*/}.csproj>$expected"
    local actual
    actual=$(printf '<%s>' "${test_args[@]}")
    if [ "$actual" != "$expected" ]; then
        echo "FAIL: $*: $actual, expected $expected"; fail=$((fail + 1))
    else
        echo "ok: $*"
    fi
}
pairs=('IDE/HexIDE.Runtime.Tests RUNTIME' 'IDE/HexIDE.Tests IDE'
       'IDE/HexIDE.Integration.Tests INTEGRATION' 'IDE/HexIDE.Runtime.Integration.Tests RUNTIME_INTEGRATION'
       'LspServer/HexIDE.VbLspServer.Tests LSP_SERVER' 'IDE/HexIDE.TwinBasic.Tests TWINBASIC')
for pair in "${pairs[@]}"; do
    read -r project key <<< "$pair"
    floor=$(sed -n "s/^  MIN_TESTS_${key}: *\([0-9]*\).*/\1/p" .github/workflows/build.yml)
    check "<--><--minimum-expected-tests><$floor>" "$project"
done
# A suite given a floor in build.yml but not listed above would go unchecked here, and the runner could refuse it
# while CI runs it (#3663).
floors=$(sed -n 's/^  MIN_TESTS_\([A-Z_]*\):.*/\1/p' .github/workflows/build.yml | sort | paste -sd ' ' -)
listed=$(for pair in "${pairs[@]}"; do echo "${pair#* }"; done | sort | paste -sd ' ' -)
if [ "$floors" != "$listed" ]; then
    echo "FAIL: build.yml has floors for $floors but this test checks $listed"; fail=$((fail + 1))
else
    echo 'ok: every floor in build.yml is checked'
fi
check '<--no-build><--><--minimum-expected-tests><1><--filter-class><*ExampleTests>' \
    IDE/HexIDE.Tests --no-build -- --filter-class '*ExampleTests'
check '<--><--minimum-expected-tests><1><--filter-not-method><*Example>' \
    IDE/HexIDE.Tests -- --filter-not-method '*Example'
check '<--><--minimum-expected-tests><1><--filter-query></*/*/Example/*>' \
    IDE/HexIDE.Tests -- --filter-query '/*/*/Example/*'
check '<--><--minimum-expected-tests><7>' IDE/HexIDE.Tests -- --minimum-expected-tests 7
check '<--><--minimum-expected-tests=7>' IDE/HexIDE.Tests -- --minimum-expected-tests=7
check '<--><--minimum-expected-tests><1><--filter-method><*Example>' \
    IDE/HexIDE.Tests -- --filter-method '*Example'
if build_arguments IDE/Unknown.Tests >/dev/null 2>&1; then
    echo 'FAIL: an unknown project must not run without a floor'; fail=$((fail + 1))
else
    echo 'ok: unknown project fails closed'
fi
mkdir -p artifacts
fixture=$(mktemp -d "$source_root/artifacts/test-floor.XXXXXX")
trap 'kill $(jobs -p) 2>/dev/null || true; rm -rf "$fixture"' EXIT
mkdir -p "$fixture/.github/workflows"
: > "$fixture/.github/workflows/build.yml"
source_root=$fixture
if build_arguments IDE/HexIDE.Tests >/dev/null 2>&1; then
    echo 'FAIL: a missing floor must not silently disable the guard'; fail=$((fail + 1))
else
    echo 'ok: missing floor fails closed'
fi

# The whole runner, on a made-up checkout: what it runs, and which old copies it clears (#8050). The runner is a copy whose
# /mnt is a folder here. Commands whose answer a test can't arrange are replaced on its PATH.
run_the_runner() {
    fixture=$(cd "$fixture" && pwd -P)
    local mnt=$fixture/mnt home=$fixture/home checkout=$fixture/mnt/d/tree bin=$fixture/bin
    local copies=$home/hexide-linux said dir
    mkdir -p "$checkout/scripts" "$checkout/.github/workflows" "$checkout/IDE/HexIDE.Tests" "$mnt/d/kept" "$mnt/e/other" \
        "$copies/.sources" "$bin"
    sed "s|/mnt/|$mnt/|g" "$PWD/scripts/test-linux.sh" > "$checkout/scripts/test-linux.sh"
    cp "$PWD/.github/workflows/build.yml" "$checkout/.github/workflows/"

    replace() { printf '#!/bin/bash\n%s\nexec %s "$@"\n' "$2" "$(command -v "$1" || echo true)" > "$bin/$1"; chmod +x "$bin/$1"; }
    replace dotnet "printf '%s\n' \"\$PWD\" \"\$*\" > '$fixture/ran'
        flock --nonblock '$copies/.sources/'tree-* true && echo unlocked >> '$fixture/ran'; exit 0"
    replace mountpoint "[ \"\$2\" = '$mnt/d' ]; exit"
    replace stat "case \"\$*\" in *denied*) echo \"stat: cannot statx '\$2': Permission denied\" >&2; exit 1 ;; esac"
    replace find "case \"\$*\" in *aged*-cmin*) exit 0 ;; *unreadable*-cmin*) exit 1 ;; esac"
    replace findmnt "echo '$copies'/mounted-*/obj; if [ -e '$fixture/measured' ]; then echo '$copies'/mounting-*/obj; fi"
    replace du "case \"\$*\" in *mounting-*) touch '$fixture/measured' ;; esac"

    name_of() { printf '%s-%s' "${1##*/}" "$(printf '%s' "$1" | sha256sum | cut -c1-8)"; }
    add_copy() {   # <folder> [checkout to record]
        mkdir -p "$copies/$1/scripts" "$copies/$1/IDE/HexIDE.Runtime" "$copies/$1/obj"
        echo x > "$copies/$1/scripts/test-linux.sh"
        if [ $# -gt 1 ]; then printf '%s\n' "$2" > "$copies/.sources/$1"; fi
    }
    recorded() { add_copy "$(name_of "$1")" "$1"; }
    expect() {   # <what it shows> <expected> <actual>
        if [ "$2" = "$3" ]; then echo "ok: $1"; else echo "FAIL: $1: '$3', expected '$2'"; fail=$((fail + 1)); fi
    }
    runner() { (cd "$checkout" && PATH=$bin:$PATH HOME=$home/ bash scripts/test-linux.sh IDE/HexIDE.Tests -- --filter-class X 2>&1); }
    cleared() { sed 's/ freeing [1-9][0-9.]*MB$/ freeing <size>/' <<< "$1" | grep -v -- '->' || true; }
    big() { head -c 3000000 /dev/zero > "$copies/$1/obj/big"; }
    left() { (cd "$copies" && for dir in * .[!.]*; do [ "$dir" = .sources ] || echo "${dir%-*}"; done | sort | paste -sd ' ' -); }

    # To go:
    recorded "$mnt/d/gone"; recorded "$mnt/d/gone two"; recorded "$mnt/d/.gone"; add_copy aged-11111111
    big aged-11111111
    # To stay, though its checkout or its age would let it go:
    recorded "$mnt/d/kept"                                                  # the checkout is there
    recorded "$mnt/e/unmounted"; recorded "$mnt/d/denied"                   # nobody can tell
    recorded /home/someone/elsewhere; add_copy other-22222222 "$mnt/d/gone" # not a copy this script would have made
    recorded "$mnt/d/mounted"; recorded "$mnt/d/mounting"                   # something is mounted in it, one of them late
    add_copy recent-33333333; add_copy unreadable-44444444                  # not old, or it can't tell
    recorded "$mnt/d/worked-in"; mkdir "$copies/$(name_of "$mnt/d/worked-in")/.git"
    mkdir -p "$copies/aged-backup-55555555/notes"; add_copy aged-7777777
    add_copy outside; mv "$copies/outside" "$fixture/"; ln -s "$fixture/outside" "$copies/aged-link-66666666"
    recorded "$mnt/d/shell"; recorded "$mnt/d/writing"; recorded "$mnt/d/running"
    (cd "$copies/$(name_of "$mnt/d/shell")/obj" && exec sleep 60) &
    sleep 60 > "$copies/$(name_of "$mnt/d/writing")/obj/log" &
    (flock --shared 7; exec sleep 60) 7>> "$copies/.sources/$(name_of "$mnt/d/running")" &
    for _ in $(seq 100); do   # until all three have started
        if [ "$(readlink /proc/$(jobs -p | head -1)/cwd)" != "$PWD" ] && [ -e "$copies/$(name_of "$mnt/d/writing")/obj/log" ] &&
            ! flock --nonblock "$copies/.sources/$(name_of "$mnt/d/running")" true; then break; fi
        sleep 0.1
    done
    printf '%s' "${checkout%ee}" > "$copies/.sources/$(name_of "$checkout")"  # this run's own record, cut short
    local stay='aged aged-backup aged-link denied elsewhere kept mounted mounting other recent tree unmounted unreadable worked-in'

    said=$(runner) || { echo "FAIL: the runner stopped: $said"; fail=$((fail + 1)); }
    expect 'only copies whose checkout is gone are removed' \
        "$(printf '%s\n' $stay shell writing running | sort | paste -sd ' ' -)" "$(left)"
    expect 'a link in the folder is not followed' 'IDE obj scripts' "$(ls "$fixture/outside" | paste -sd ' ' -)"
    expect 'it says what it removed, in one line' "test-linux.sh: removed 4 old copies from $copies, freeing <size>" "$(cleared "$said")"
    expect 'dotnet runs in the copy, holding its lock' \
        "$copies/$(name_of "$checkout")/IDE/HexIDE.Tests|test --project HexIDE.Tests.csproj -- --minimum-expected-tests 1 --filter-class X" \
        "$(paste -sd '|' "$fixture/ran")"
    expect 'the copy has its checkout recorded' "$checkout" "$(cat "$copies/.sources/$(name_of "$checkout")")"

    kill $(jobs -p); wait 2>/dev/null || true
    rm -r "$copies/$(name_of "$mnt/d/shell")"
    big "$(name_of "$mnt/d/writing")"; mv "$copies" "$fixture/moved"; ln -s "$fixture/moved" "$copies"
    expect 'a linked folder of copies is left alone' '' "$(cleared "$(runner)")"
    rm "$copies"; mv "$fixture/moved" "$copies"; rm -r "$copies/$(name_of "$mnt/d/running")"
    expect 'one that was in use goes next time' "test-linux.sh: removed 1 old copy from $copies, freeing <size>" "$(cleared "$(runner)")"
    add_copy "$(name_of "$mnt/d/writing")"   # a new folder, whose name was a copy's until now
    expect 'it says nothing when there is nothing to remove' '' "$(cleared "$(runner)")"
    rm -r "$copies/$(name_of "$mnt/d/writing")"
    expect 'and the others are still there' "$stay" "$(left)"
    expect 'without a home folder it makes no copy' "$stay" \
        "$(cd "$checkout"; HOME= PATH=$bin:$PATH bash scripts/test-linux.sh IDE/HexIDE.Tests >/dev/null 2>&1 || ls -d hexide-linux 2>/dev/null; left)"
}
if [ "$(uname -s)" = Linux ]; then run_the_runner; else echo 'skipped: running the runner needs Linux'; fi
if [ "$fail" -ne 0 ]; then
    echo "$fail failed checks"; exit 1
fi
