## `Val`, `CLng` and `CDbl` of hexadecimal and octal text (2026-12-25, `/make`, native and p-code, SP6)

**The probe.** VB6 SP6 `/make`, each EXE run on the Win10 guest on 2026-12-25 (hexide-vb6). Native code and p-code agree in every row. 65 texts, each through `Val`, `CLng`, `CDbl` and `IsNumeric`.

**A `&` at the end makes `Val` read four hexadecimal digits as a Long,** as in a literal. Without it they're an Integer, so `&HFFFF` is -1.

| Text | `Val` | `CLng` | `CDbl` | `IsNumeric` |
|---|---|---|---|---|
| `&HFFFF` | **-1** | **65535** | 65535 | True |
| **`&HFFFF&`**, `&HFFFF#`, `&HFFFF!`, `&HFFFF@` | **65535** | 13 | 13 | False |
| `&HFFFF%` | -1 | 13 | 13 | False |
| `&H8000`; `&H8000&` | -32768; **32768** | 32768; 13 | | True; False |
| `&H10000`, `&H10000&` | 65536 | 65536; 13 | | True; False |
| `&H10000%` | **error 6** | 13 | 13 | False |
| `&HFFFFFFFF`, `&HFFFFFFFF&` | -1 | -1; 13 | -1; 13 | True; False |
| `&H100000000` | 0: only the last eight digits count | 6 | 4294967296 | True |
| `&HFFFFFFFFFFFF` | -1 | **13** | 281474976710655 | True |
| `&O17`; `&O177777`; `&O177777&` | 15; -1; **65535** | 15; 65535; 13 | | True; True; False |
| **`&17`**; `&177777&` | **15,** octal without the `O`; 65535 | 15; 13 | 15; 13 | True; False |
| `& HFF`, `&H FF`, `&HF F` | 255: spaces don't count | 13 | 13 | False |
| `&HFFFF &` | 65535 | 13 | 13 | False |
| `&HFG`, `&HFF.5`, `&HFF,5`, `&O18` | 15, 255, 255, 1: up to there | 13 | 13 | False |
| `&HFFFF&1` | 65535 | 13 | 13 | False |
| `&H1E2`; `&H1E+2` | 482; 30 | 482; 13 | 482; 13 | True; False |
| `-&HFF`, `+&HFF`, `0&HFF`, `&HG`, `&H`, `&B1`, `H1F`, `0x1F` | 0 | 13 | 13 | False |

- **`CLng` and `CDbl` don't have the Integer step:** `CLng("&HFFFF")` is 65535 where `Val` gives -1. (discriminating: `&HFFFF`)
- `Val("5&")`, `Val("1E2&")` and `Val("1.5!")` read the number and leave the rest: 5, 100, 1.5.

**HexIDE** at `6b3fbd8ec` gives -1 for `Val("&HFFFF&")` and 0 for `Val("&17")`; 55 of the 68 rows are right.
