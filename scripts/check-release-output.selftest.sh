#!/usr/bin/env bash
set -euo pipefail
script="$(cd "$(dirname "$0")" && pwd)/check-release-output.sh"
fixture="$(mktemp -d)"
trap 'rm -rf "$fixture"' EXIT

clean() {
    rm -rf "$fixture"/*
    for file in HexIDE.Desktop.dll HexIDE.Desktop.deps.json HexIDE.Desktop.runtimeconfig.json \
                LICENSE THIRD-PARTY-NOTICES.md; do
        printf '{}' > "$fixture/$file"
    done
}
reject() {
    if bash "$script" "$fixture" > /dev/null 2>&1; then
        echo "Release guard accepted $1" >&2
        exit 1
    fi
}
clean
bash "$script" "$fixture"
for entry in 'HexIDE.Desktop.dll:HexIDE.Desktop.Server' \
             'HexIDE.Desktop.deps.json:ModelContextProtocol/1.0' \
             'HexIDE.Desktop.runtimeconfig.json:Microsoft.AspNetCore.App'; do
    clean
    printf '%s' "${entry#*:}" >> "$fixture/${entry%%:*}"
    reject "$entry"
done
for dependency in Microsoft.AspNetCore.Hosting.dll ModelContextProtocol.Core.dll; do
    clean
    mkdir "$fixture/nested"
    touch "$fixture/nested/$dependency"
    reject "$dependency"
done
for packer in HexIDE.AddinPacker.exe HexIDE.AddinPacker.deps.json HexIDE.AddinPacker.runtimeconfig.json \
              nested/HexIDE.AddinPacker.dll hexide-pack.exe; do
    clean
    mkdir -p "$fixture/nested"
    printf '{}' > "$fixture/$packer"
    reject "$packer"
done
for provider in HexIDE.Runtime.dll LanguageExt.Core.dll nested/HexIDE.Runtime.dll; do
    clean
    mkdir -p "$fixture/nested"
    printf 'x' > "$fixture/$provider"
    reject "$provider"
done
clean
printf '"HexIDE.Runtime/1.0.0"' >> "$fixture/HexIDE.Desktop.deps.json"
reject 'deps.json naming the provider'
clean
printf 'x' > "$fixture/HexIDE.VbLspServer.dll"
reject 'the language server without its parser runtime'
# The package and the headless runner may carry the provider; the server with its parser runtime is accepted.
clean
mkdir -p "$fixture/addins/hexide.basic" "$fixture/standalone"
printf 'x' > "$fixture/addins/hexide.basic/HexIDE.Runtime.dll"
printf 'x' > "$fixture/addins/hexide.basic/LanguageExt.Core.dll"
printf 'x' > "$fixture/standalone/HexIDE.Runtime.dll"
printf 'x' > "$fixture/HexIDE.VbLspServer.dll"
printf 'x' > "$fixture/Antlr4.Runtime.Standard.dll"
bash "$script" "$fixture"
clean
rm "$fixture/HexIDE.Desktop.dll"
reject 'missing assembly'
for notice in LICENSE THIRD-PARTY-NOTICES.md; do
    clean
    rm "$fixture/$notice"
    reject "missing $notice"
done
echo 'Release guard self-test passed (eighteen rejected fixtures)'
