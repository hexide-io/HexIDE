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
# Release composes no Basic provider: VB6 arrives as the signed hexide.basic package under addins/, so the provider and the
# library only it brings never sit beside the IDE (#6392). The headless runner keeps its own copy under standalone/.
if find "$output" \( -path "$output/addins" -o -path "$output/standalone" \) -prune -o -type f \
        \( -iname 'HexIDE.Runtime.dll' -o -iname 'LanguageExt.Core.dll' \) -print | grep -q .; then
    echo "Release output carries the Basic provider beside the IDE; it ships only as the hexide.basic package" >&2
    exit 1
fi
if grep -aq '"HexIDE\.Runtime' "$output/HexIDE.Desktop.deps.json"; then
    echo "Release output's deps.json names the Basic provider, so the IDE would compose it" >&2
    exit 1
fi
# The bundled language server's parser runtime, which the provider used to bring along. Without it the server starts and
# answers initialize, then parses nothing (measured, #6392).
if [ -e "$output/HexIDE.VbLspServer.dll" ] && [ ! -s "$output/Antlr4.Runtime.Standard.dll" ]; then
    echo "Release output has the VB6 language server without Antlr4.Runtime.Standard.dll, which it needs to parse" >&2
    exit 1
fi
echo "Release output excludes the automation server and its dependencies, the add-in packer and the composed provider"
