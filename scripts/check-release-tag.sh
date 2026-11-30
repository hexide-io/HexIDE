#!/usr/bin/env bash
# Checks the tag publish.yml was dispatched with, before any step uses it (#5924): first its shape, then that it names
# the version Directory.Build.props says is being built.
#
# The tag goes on to name the release, its links and the macOS bundle's version, so only a version's characters may pass:
# v, three numbers, and an optional suffix of letters, digits and dots, such as v0.9.0 or v1.0.0-beta.1. Every tag
# released before this check matched it (v0.1.0 to v0.8.0, read 2026-11-30).
#
# Usage: check-release-tag.sh <tag> [Directory.Build.props]. A refusal prints the tag quoted, on a line of its own that
# doesn't start with ::, so a tag holding a newline can't add a workflow command of its own.
set -euo pipefail
export LC_ALL=C

tag="${1-}"
props="${2:-IDE/Directory.Build.props}"

# [[ =~ ]] matches the whole string, where grep would match one line of it and let a second line through.
if ! [[ $tag =~ ^v[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.]+)?$ ]]; then
    printf 'requested tag: %q\n' "$tag"
    echo "::error title=Not a release tag::A release tag is v and a version, such as v0.9.0 or v1.0.0-beta.1. Nothing was built."
    exit 1
fi

version=$(grep -oP '(?<=<Version>)[^<]+' "$props" | head -1)
echo "Directory.Build.props <Version> = $version"
echo "requested tag              = $tag"
if [ "$tag" != "v$version" ]; then
    echo "::error::Tag '$tag' does not match <Version> '$version'. Bump Directory.Build.props, or tag v$version."
    exit 1
fi
