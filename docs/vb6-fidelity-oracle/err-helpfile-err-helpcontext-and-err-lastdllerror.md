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

- **So does a number VB6 has no text for:** 100, 500, 512 and 513 read "Application-defined or object-defined error" and still give 1000100 and so on. The line lies somewhere between 513 and 999. (scope: nothing between them was tried)
- **Negative numbers** (`vbObjectError + n`, -1, -5): 1000440, with a description and without. `&H80070005` becomes error 70 with 1000070, and `&H800A000D` 13 with 1000013.
- `Err.HelpFile` stays `""` throughout.

**HexIDE** at `6b3fbd8ec` gives 1000095 for every number without a text of VB6's own, so 100, 500, 512 and 513 differ, and 999 and up with a description.
