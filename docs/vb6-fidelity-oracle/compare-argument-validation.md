# A compare argument, and when it is checked

Provenance: hexide-int's measurement comment on hexide-io/HexIDE#881,
reported from vb6.exe SP6, native and p-code agreeing, and referenced there as
PR #2279, commit 4324912b. This records the supplied measurements, not a new probe.

A compare of 0 is binary and 1 text. InStr and StrComp reject 2 with error 5;
InStrRev, Split and Replace use text for 2. All five use text for 3, 4 and 1033;
3000 and -1 raise 5 where validation occurs. Whether accepted locale identifiers
select their own locale or simply text comparison remains unmeasured.

InStrRev, Split and Replace validate on every path. The measured empty paths
include `InStrRev("", "x", -1, c)`, `Split("", ",", -1, c)`,
`Split("abc", ",", 0, c)`, `Replace("", "a", "b", 1, -1, c)` and
Replace with count 0, using c = 2, -1 and 3000.

InStr skips validation for Null string1 (returns Null), empty string1 (0),
and empty string2 (start, including start 5 against "abc"). It validates on
other paths, including start past the end and a find longer than string1.
StrComp returns Null for a Null string for every measured compare. Otherwise
it rejects 2 even for two empty strings; -1 and 3000 are checked only when
both strings are non-empty. `StrComp("", "a", -1)` returns -1.

Compare conversion rounds to even: 0.4 and -0.4 select binary, 0.6 and the
String "1" select text. 1.5 and 2.5 read as 2 (error 5 in InStr and StrComp,
text in Split). A Null compare raises 94.

## More locale identifiers, and Filter with 2 (2026-12-22, #7582, SP6)

**The question.** Above, 3, 4 and 1033 compare as text, and 3000 raises 5. Which other values do, does `Filter` behave
as `InStrRev`, `Split` and `Replace` do, and does a valid identifier select its own locale?

**The probe.** `InStrRev`, `Replace`, `Split`, `Filter` and `StrComp` were each called on `"I"` against `"i"`, U+0130
against `"i"`, and `"I"` against U+0131, for compares 0 to 5, 1033, 2057, 1031, 1055 (Turkish), 1068, 4096, 3000, 4095,
32767 and 65536. hexide-docs wrote the project. hexide-frm built it with `/make` as native code and as p-code, and ran
it on the Win10 guest, whose user locale is en-GB. The two builds wrote the same lines.

| Compare | All five functions |
|---|---|
| 0 | binary: `"I"` doesn't match `"i"` |
| 1, 3, 4, 5, 1033, 2057, 1031, 1055, 1068, 4096 | text: `"I"` matches `"i"`, U+0130 doesn't match `"i"`, and `"I"` doesn't match U+0131 |
| 2 | `InStrRev`, `Replace` and `Split`: text. `Filter` and `StrComp`: 5 |
| 3000, 4095, 32767, 65536 | 5 |

**What it shows.**
- **`Filter` rejects 2, as `StrComp` and `InStr` do.**
- **5 and 4096 are accepted, and 4095 and 65536 aren't.**
- **Turkish, 1055, matched `"I"` with `"i"`,** as text does, where Turkish casing would pair `"I"` with U+0131.
  Reasoned, not checked: Windows' case-insensitive comparison may not apply a locale's own casing. If so, this row can't
  tell "in that locale" from "as text", and that question stays open.
