#!/usr/bin/env bash
# Self-test for check-release-tag.sh (#5924).
set -euo pipefail
script="$(cd "$(dirname "$0")" && pwd)/check-release-tag.sh"
dir="$(mktemp -d)"
trap 'rm -rf "$dir"' EXIT

props() { printf '<Project>\n  <PropertyGroup>\n    <Version>%s</Version>\n  </PropertyGroup>\n</Project>\n' "$1" > "$dir/props"; }

allows() {
    props "$2"
    if ! bash "$script" "$1" "$dir/props" > /dev/null 2>&1; then
        echo "refused $(printf '%q' "$1") with <Version> $2" >&2
        exit 1
    fi
}
# A refusal prints exactly one workflow command, its own error, whatever the tag holds.
refuses() {
    props "$2"
    local out
    if out=$(cd "$dir" && bash "$script" "$1" "$dir/props" 2>&1); then
        echo "allowed $(printf '%q' "$1") with <Version> $2" >&2
        exit 1
    fi
    if [ "$(grep -c '^::' <<< "$out")" != 1 ] || ! grep -q '^::error' <<< "$out"; then
        echo "refusing $(printf '%q' "$1") printed workflow commands other than its error:" >&2
        echo "$out" >&2
        exit 1
    fi
    if [ -e "$dir/pwned" ]; then
        echo "checking $(printf '%q' "$1") ran it" >&2
        exit 1
    fi
}

allows v0.9.0 0.9.0
allows v1.0.0-beta.1 1.0.0-beta.1
allows v10.20.300 10.20.300
refuses v1.0.0 0.9.0                       # a shape that's fine, but not the version being built
refuses 0.9.0 0.9.0                        # no v
refuses V0.9.0 0.9.0
refuses v0.9 0.9
refuses v0.9.0- 0.9.0-                     # an empty suffix
refuses v0.9.0+build 0.9.0+build
refuses v0.9.0_1 0.9.0_1
refuses '' ''
refuses ' v0.9.0' 0.9.0
refuses 'v0.9.0 ' 0.9.0
refuses "v0.9.0'; touch pwned; '" 0.9.0     # what #5924 found: a quote that ends the string it was pasted into
# shellcheck disable=SC2016 # the tag holds the expansion, unexpanded, as a dispatch would send it
refuses 'v0.9.0$(touch pwned)' 0.9.0
# shellcheck disable=SC2016
refuses 'v0.9.0`touch pwned`' 0.9.0
refuses $'v0.9.0\n::warning::injected' 0.9.0      # a second line can't pass, or print a command of its own
refuses $'v0.9.0\r' 0.9.0
refuses $'v0.9.0\n' 0.9.0
refuses 'v０.9.0' 0.9.0                     # a fullwidth digit
echo "check-release-tag self-test: OK"
