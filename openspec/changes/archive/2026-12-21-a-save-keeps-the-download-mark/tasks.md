## 1. The mark through a save

- [x] 1.1 `DownloadMark` reads, writes and removes the platform's mark as it is, `internal` to Core.
- [x] 1.2 The atomic write hands its temporary file to a hook before it replaces the destination.
- [x] 1.3 A save of a form, a module, the project file or its edited text writes the mark CodeTrust kept, until a Yes.
- [x] 1.4 A mark that can't be written refuses the save with a message; a volume that can't hold one saves without it.

## 2. A Yes removes the marks it named

- [x] 2.1 A run Yes removes each listed downloaded file's mark that HexIDE read, where the file still holds its bytes.
- [x] 2.2 The question says so when it will; no other answer removes a mark.

## 3. Tests, strings and docs

- [x] 3.1 Tests on the real mark, a mutant per gate, and the Standalone flag left alone.
- [x] 3.2 The question's new paragraph and the refusal in every shipped pack.
- [x] 3.3 `docs/untrusted-code.md` says how long a mark lasts and what removes it.
