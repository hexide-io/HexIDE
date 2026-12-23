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

## Which letters a search finds under a locale identifier, and what it replaces (2026-12-22, #7689, `/make`, native and p-code, SP6)

**The question.** The section above found that `StrComp` can call two strings equal where `InStr`, `InStrRev`,
`Replace`, `Split` and `Filter` don't find one in the other. What decides it?

**The guess tested:** that a search first turns both strings into the locale's ANSI code page, so a letter the page
lacks can't match.

**The probe** (hexide-docs). 36 pairs of strings, each tried with 27 compares, on the Win10 guest, whose locale is
en-GB. The five searching functions agreed with each other in every case.

**Most pairs gave one answer for every compare from 1 up:**

| Pairs | `StrComp` | Searches |
|---|---|---|
| Cyrillic, Greek and Latin letters that differ only in case: д and Д, α and Α, Ā and ā, é and É, ő and Ő, ð and Ð, æ and Æ, ａ and Ａ (full width) | 0 | found |
| hiragana あ and katakana ア; full-width ａ and a; e with a combining accent, and é | **0** | **not found** |
| д and ж, α and a, Ā and A, é and e, ø and o, å and aa, あ and い, ’ and ', ı and I, İ and i, "co-op" and "coop" | not 0 | not found |
| "a" with a soft hyphen, and "a" | 0 | found |

**Four pairs depended on the compare.** "Found" means both ways round:

| Compare | æ and "ae" | ß and "ss" | œ and "oe" | þ and "th" |
|---|---|---|---|---|
| 1; 1033 English; 1031 German; 1036 French | found | found | found | found |
| 1055 Turkish | found | found | found | not found |
| 1030 Danish | not found, and `StrComp` isn't 0 | found | found | not found |
| 1038 Hungarian | not found | found | not found | not found |
| 1027 Catalan; 1049 Russian; 1032 Greek; 1041 Japanese; 1042 Korean; 2052 and 1028 Chinese; 1037 Hebrew; 1025 Arabic | not found | not found | not found | not found |
| 3, 4, 5, 7, 9, 12, 14, 17, 25 and 4096 | not found | not found | not found | not found |

`StrComp` gave 0 for all four pairs everywhere but Danish æ.

**The guess fits most of it, and fails.** The Hungarian page, 1250, has ß and none of the other three. The Turkish page,
1254, has all but þ. The Russian, Greek, Hebrew, Arabic and Asian pages have none. But Catalan uses 1252, which has all
four, and found none. Danish uses it too, and didn't find þ. The neutral identifiers 7, 9 and 12 are German, English and
French without a country, and found none. Measured, but no rule I would defend.

**What a match covers.** `InStr`, `InStrRev`, `Replace` with "*", and `Split` with "|" between the pieces:

| In | Find | 1, 1033 and 1031 | 1038 | 3 and 1041 |
|---|---|---|---|---|
| `xæyAEz` | `ae` | 2, 4, `x*y*z`, `x\|y\|z` | 4, 4, `xæy*z`, `xæy\|z` | as 1038 |
| `xaeyÆz` | `æ` | 2, 5, `x*y*z`, `x\|y\|z` | 5, 5, `xaey*z`, `xaey\|z` | as 1038 |
| `xssyßz` | `ss` | 2, 5, `x*y*z`, `x\|y\|z` | as 1 | 2, 2, `x*yßz`, `x\|yßz` |
| `xssyßz` | `ß` | 2, 5, `x*y*z`, `x\|y\|z` | as 1 | 5, 5, `xssy*z`, `xssy\|z` |
| `xSsy` | `ß` | 2, 2, `x*y`, `x\|y` | as 1 | 0, 0, unchanged |
| `sss` | `ß` | 1, 2, `*s`, `\|s` | as 1 | 0, 0, unchanged |
| `ßs` | `ss` | 1, 1, `*s`, `\|s` | as 1 | 0, 0, unchanged |
| `sß` | `ss` | **1, 2, `s*`, `s\|`** | as 1 | 0, 0, unchanged |
| `æe` | `ae` | 1, 1, `*e`, `\|e` | 0, 0, unchanged | 0, 0, unchanged |
| `a-b-ab` | `ab` | 5, 5, `a-b-*`, `a-b-\|` | the same | the same |

- **A match takes as many characters as it needs in the searched string:** two for "ae", one for "æ".
- **`sß` searched for `ss` disagrees with itself:** `InStr` says 1, where `Replace` and `Split` match the ß at 2.

**Not measured:** a guest with another ANSI code page.

## Another 25 locale identifiers, and invalid ones with nothing to compare (2026-12-22, #7689, `/make`, native and p-code, SP6)

**The question.** Which identifiers find æ, ß, œ and þ, beyond those above? And does an invalid identifier raise when a
string is empty or the count is 0?

**The probe** (hexide-docs, on the Win10 guest, whose locale is en-GB). 11 pairs of strings by 25 compares, with
`StrComp`, `InStr`, `InStrRev`, `Replace`, `Split` and `Filter`. "Found" is all five searching functions looking for the
letters in the single character, and `StrComp("æ", "ae", c)` is 0 unless it's given. The two builds agreed. Æ and "AE",
Œ and "OE", and Þ and "TH" gave what the small letters did.

| Compare | æ and "ae" | ß and "ss" | œ and "oe" | þ and "th" |
|---|---|---|---|---|
| 1, text | found | found | found | found |
| 2057 English (UK) | found | found | found | found |
| 1034, 3082 Spanish | found | found | found | found |
| 1053 Swedish | found | found | found | found |
| 1044 Norwegian | not found, `StrComp` 1 | found | found | not found |
| 1029 Czech | not found | found | not found | not found |
| 2055 German (Swiss), 1043 Dutch, 1040 Italian, 1046 and 2070 Portuguese | found | found | found | found |
| 1035 Finnish | found | found | found | found |
| 1045 Polish | not found | found | not found | not found |
| 1068 Azeri, 1058 Ukrainian, 1054 Thai, 1066 Vietnamese | not found | not found | not found | not found |
| 100, 2048, and the neutral 8, 10, 16 and 22 | not found | not found | not found | not found |
| 1024, the user's default | **by three of the five** | **by three of the five** | **by three of the five** | **by three of the five** |

- **1024 splits the five:** `InStrRev`, `Replace` and `Split` find the letter, and `InStr` and `Filter` don't. Every
  other identifier had them agree.
- **2048 isn't 1024.** Both should mean the machine's own locale here, English, where all four are found.
- **`StrComp` was 0 for all four pairs** everywhere but Norwegian æ, which gave 1.
- **"I" and "i" were equal and found** under all 25.
- **ä and "ae", ö and "oe", å and "aa"** were never found. `StrComp` gave -1, except 1 in Swedish and Finnish for all
  three, in Norwegian for ä and ö, and in Azeri for ö.

**An invalid identifier with nothing to compare.** 3000, 4095, 32767, 65535 and 65536 gave the same:

| Call | An invalid identifier | 3 and 1033 |
|---|---|---|
| `InStrRev("", "x", -1, c)` | **5** | 0 |
| `Split("", ",", -1, c)`; `Split("abc", ",", 0, c)` | **5**, both | an empty array, both |
| `Replace("", "a", "b", 1, -1, c)`; `Replace("abc", "a", "b", 1, 0, c)` | **5**, both | `""`; `abc` |
| `InStr(1, "", "a", c)`; `InStr(1, "abc", "", c)` | 0; 1 | 0; 1 |
| `Filter(Array("abc"), "", True, c)` | the one element | the one element |

**So `InStrRev`, `Split` and `Replace` check the identifier first,** and `InStr` and `Filter` answer an empty string
without looking at it.
