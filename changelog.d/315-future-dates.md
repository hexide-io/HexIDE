### Security

- **A revocation list dated more than a day in the future is refused** (#315). HexIDE keeps the newest list it has seen, so a
  single false one dated years ahead, signed with a stolen root key, would have kept every later list out for good. The packer
  won't sign one either.
