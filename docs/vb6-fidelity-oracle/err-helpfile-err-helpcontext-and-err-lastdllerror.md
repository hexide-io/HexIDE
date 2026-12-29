## Err.HelpFile, Err.HelpContext and Err.LastDllError (2026-10-28, #2527)

Measured on vb6.exe SP6, every row built native and as p-code, which logged the same lines. The oracle VM is an en-GB machine: `Format(1234.5, "Currency")` is `£1,234.50` and a date reads `28/10/2026`.

**What the rows say:**
- Fresh, `HelpFile` is `""` and `HelpContext` 0, a Long. `Err.Clear` puts both back.
- `Err.Raise` sets both from its arguments. **When `HelpContext` is omitted, an error VB6 itself knows gets 1000000 plus
  its number** (5 gives 1000005, and 11 and 6 raised by division and overflow give 1000011 and 1000006). An
  application-defined number (1000) gets 1000095. `HelpFile` stays `""` when omitted, and `App.HelpFile` is `""` here.
- Both can be written. `HelpContext` takes a numeric String and 70000; it is a Long.
- **`LastDllError` is 0, a Long, and read-only**: `Err.LastDllError = 3` is VB6's compile-time "Can't assign to read-only
  property". VB6 sets it after each call to a `Declare`d function. HexIDE skips `Declare` (MISSING_LANGUAGE's `Declare` row).

| Read | Logged |
|---|---|
| `fresh` | `HelpFile [] HelpContext 0 Long LastDllError 0 Long` |
| `Raise 5, src, desc, help.hlp, 77` | `HelpFile [help.hlp] HelpContext 77` |
| `after Clear` | `HelpFile [] HelpContext 0` |
| `Raise 5` | `HelpFile [] HelpContext 1000005 Description [Invalid procedure call or argument]` |
| `Raise 1000` | `HelpFile [] HelpContext 1000095 Description [Application-defined or object-defined error]` |
| `1 / 0` | `Number 11 HelpFile [] HelpContext 1000011` |
| `overflow` | `Number 6 HelpFile [] HelpContext 1000006` |
| `set HelpFile and HelpContext` | `err 0 [mine.chm] 12` |
| `HelpContext = "13"` | `err 0 13 Long` |
| `HelpContext = 70000` | `err 0 70000` |
| `GetFileAttributes(missing)` | `-1 LastDllError 3 Number 0` |
| `GetFileAttributes(C:\Windows)` | `16 LastDllError 0` |
| `after Clear` | `LastDllError 0` |
| `Raise 5, , , h.hlp` | `HelpFile [h.hlp] HelpContext 1000005` |
| `Raise 5, , , , 9` | `HelpFile [] HelpContext 9` |
| `App.HelpFile []` |  |

## Err.HelpContext when the error has a description of its own (2026-12-25, `/make`, native and p-code, SP6)

**The probe.** VB6 SP6 `/make`, each EXE run on the Win10 guest on 2026-12-25 (hexide-vb6). Native code and p-code agree in every row. 39 numbers from 3 to 65535, five ways each, and ten negative ones.

**The section above has 1000095 for `Err.Raise 1000`. That's only so without a description.** With one, it's 1000000 plus the number, as for VB6's own errors.

| | 3 to 513 | 999, 1000, 1001, 5000, 31999 and up |
|---|---|---|
| `Err.Raise n`, `Error n` | 1000000 + n | **1000095** |
| `Err.Raise n, , "own text"` | 1000000 + n | **1000000 + n** |
| `Err.Raise n, , , , 7` | 7 | 7 |
| `Err.Number = n` | 0 | 0 |

- **So does a number VB6 has no text for:** 100, 500, 512 and 513 read "Application-defined or object-defined error" and still give 1000100 and so on. (scope: nothing between them was tried)
- **Negative numbers** (`vbObjectError + n`, -1, -5): 1000440, with a description and without. `&H80070005` becomes error 70 with 1000070, and `&H800A000D` 13 with 1000013.
- `Err.HelpFile` stays `""` throughout.

**HexIDE** at `6b3fbd8ec` gives 1000095 for every number without a text of VB6's own, so 100, 500, 512 and 513 differ, and 999 and up with a description.

### Every number from 1 to 65535, and VB6's own IDE beside the EXE (2026-12-26, #8869, SP6)

**The probe.** One program raised every number in six ways and logged where `Err.HelpContext` changes. It ran as a native EXE, as a p-code EXE and in VB6's IDE
(`vb6.exe /runexit`). The two EXEs agree.

| | an EXE | **VB6's IDE** |
|---|---|---|
| `Err.Raise n`, `Error n` | 1000000 + n up to **746**, 1000095 from 747 | 1000000 + n for the 74 numbers below, **1000095 for all others** |
| `Err.Raise n, , "own text"`, with an empty text, and with an `Err.Description` set before | 1000000 + n, every number | the same |

- **The IDE goes by whether VB6 has a text for the number:** 3, 5 to 7, 9 to 11, 13, 14, 16 to 18, 20, 28, 35, 47 to 49, 51 to 55, 57 to 59, 61 to 63, 67, 68, 70, 71, 74 to
  76, 91 to 98, 321, 322, 325, 380 to 383, 385, 387, 393, 394, 422 to 424, 429, 430, 432, 438, 440, 442, 443, 445 to 455, 457 to 463, 481, 482, 735, 744 and 746. (discriminating:
  `Err.Raise 100` is 1000095 in the IDE and 1000100 in an EXE)
- **A number that comes from an HRESULT goes the same way:** `&H800A0001` is 1000095 in the IDE and 1000001 in an EXE.
- **An `Err.HelpContext` set before stays,** as a Description does: 9 after `Err.HelpContext = 9: Err.Raise 5`. **So does the last error's,** when nothing cleared it: `Err.Raise 5`
  and then `Err.Raise 1000` is 1000 with 1000005, also with a text of its own, and `Err.HelpFile` stays too. A run-time error and `Error n` have their own, and 0 is none:
  after `Err.HelpContext = 0` the next one has its own. (81 pairs of errors and 14 more, in the IDE and in an EXE, which differ only where `Err.Raise 100` came first)
- **`Err.Raise 0` and `Err.Raise 65536` are error 5 as VB6 raises it itself:** source, description, help file and context given with them don't count, and those set before
  do.
- `Err.HelpFile` is empty in an EXE. The IDE gives its own, `C:\Windows\Help\VBENLR98.CHM`.

**HexIDE** goes by the IDE since #8869.
