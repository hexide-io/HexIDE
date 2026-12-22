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

## A locale identifier compares in its own locale (2026-12-22, #7689, `/make`, native and p-code, SP6)

**The question.** `InStrRev`, `Replace`, `Split`, `Filter` and `StrComp` accept a locale identifier. Do they compare in
that locale, or as text? The earlier Turkish rows didn't say.

**The probe.** c7689, VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-22 (hexide-int). The two builds logged the same lines. The guest's locale is en-GB. Each pair was tried with `StrComp(a, b, n)`, and by
searching for the second String inside the first with `InStr`, `InStrRev`, `Replace`, `Split` and `Filter`. The five
searching functions agreed with each other in every row.

| Compare | "ae" and "æ": `StrComp`, searches | "ss" and "ß" | "ccs" and "cscs" | "aa" and "å": `StrComp` |
|---|---|---|---|---|
| 0, binary | -1, not found | -1, not found | -1, not found | -1 |
| 1, text | 0, found | 0, found | -1, not found | 1 |
| 3 | **0, not found** | **0, not found** | -1, not found | 1 |
| 1033 English (US), 2057 English (UK) | 0, found | 0, found | -1, not found | 1 |
| 1031 German | 0, found | 0, found | -1, not found | 1 |
| 1034, 3082 Spanish | 0, found | 0, found | -1, not found | 1 |
| 1055 Turkish | 0, found | 0, found | -1, not found | 1 |
| 1053 Swedish | 0, found | 0, found | -1, not found | **-1** |
| 1030 Danish, 1044 Norwegian | **-1, not found** | 0, found | -1, not found | 1 |
| 1038 Hungarian | 0, not found | 0, found | **0, not found** | 1 |
| 1041 Japanese | 0, not found | 0, not found | -1, not found | 1 |

| Pair | Every compare from 1 up |
|---|---|
| "I" and "i" | 0, found |
| "I" and "ı"; "İ" and "i" | not equal, not found, 1055 included |
| "v" and "w" | -1, not found |
| "a" and full-width "ａ"; hiragana and katakana "a" | **`StrComp` 0, but not found** |

"AA" and "å" gave what "aa" and "å" did. No compare made them equal.

**What it shows.**
- **A valid identifier compares in its own locale** (discriminating: `1030 Danish, 1044 Norwegian`,
  `1038 Hungarian`; rules out comparing as text, which gives row `1, text` for all of them).
- **3 isn't text either.** It gave 1041's answers in this table.
- **`StrComp` answering 0 doesn't mean a search finds it** (discriminating: `3`; rules out one comparison behind all
  six functions).

**Not measured:** why the searches part from `StrComp`, and any guest locale but en-GB.
