# The first-party trust chain: public records only

This folder holds the public half of HexIDE's v1 signing chain (#4109). The first-party bundled add-ins (AI Chat,
TestAddin) are packed with these records, and HexIDE embeds copies of both public keys.

```
hexide-root.pub          root PUBLIC key; a copy is embedded in HexIDE at IDE/HexIDE/Addins/Trust/
hexide-firstparty.pub    first-party publisher PUBLIC key; a copy is embedded there too
intermediate.json/.sig   intermediate record, signed by the root
publisher.json/.sig      first-party publisher record, signed by the intermediate
```

HexIDE verifies every package against the embedded root (see `HexIDE.Addins.PackageVerifier`).

**No private key belongs here.** The root and intermediate keys are kept offline. The first-party key is a release
secret that only `publish.yml`'s signing job reads (#4740). So a clone has no `firstparty.key`: it builds cleanly and
bundles no first-party add-ins, and CI packs them with a throwaway chain of its own. A `firstparty.key` left here from
the alpha chain makes the Desktop build fail, because `pack` refuses a key that `publisher.json` doesn't name (#5318).
Remove it.

**The signed records are exact bytes.** `.gitattributes` stores and checks out `intermediate.json` and `publisher.json`
unchanged (`-text`) on every OS. Don't re-save them in an editor. `CommittedFirstPartyChainTests` verifies them against
the root and first-party keys the IDE embeds (#4529).

## Release tooling

`genkeys <dir>` makes a development chain in a folder of your choice. For release identities, separate private-key
outputs and the root rotation checklist, see the [packer README](../README.md).
