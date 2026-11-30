#!/usr/bin/env bash
# Check the built distribution, including framework references (which are not copied as DLLs).
set -euo pipefail
output="${1:?usage: check-release-output.sh <Desktop output directory>}"

for file in HexIDE.Desktop.dll HexIDE.Desktop.deps.json HexIDE.Desktop.runtimeconfig.json LICENSE THIRD-PARTY-NOTICES.md; do
    if [ ! -s "$output/$file" ]; then
        echo "Missing Release output: $output/$file" >&2
        exit 1
    fi
done

if grep -aEq 'HexIDE\.Desktop\.Server|Microsoft\.AspNetCore|ModelContextProtocol' \
    "$output/HexIDE.Desktop.dll" "$output/HexIDE.Desktop.deps.json" \
    "$output/HexIDE.Desktop.runtimeconfig.json"; then
    echo "Release output contains the automation server or its dependencies" >&2
    exit 1
fi

if find "$output" -type f \( -iname 'Microsoft.AspNetCore*.dll' -o -iname 'ModelContextProtocol*.dll' \) -print -quit | grep -q .; then
    echo "Release output carries automation dependencies" >&2
    exit 1
fi
# The add-in packer builds beside the IDE so the first-party add-ins can be packed, but never ships with it (#5571).
# hexide-pack is a download of its own (#5317), never part of the IDE either.
if find "$output" -type f \( -iname 'HexIDE.AddinPacker*' -o -iname 'hexide-pack*' \) -print -quit | grep -q .; then
    echo "Release output carries the add-in packer" >&2
    exit 1
fi
echo "Release output excludes the automation server and its dependencies, and the add-in packer"
