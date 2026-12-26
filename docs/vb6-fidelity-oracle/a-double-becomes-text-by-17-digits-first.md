## A Double becomes text by way of 17 digits (2026-12-26, `/make`, native and p-code, SP6)

**The question.** `CStr(5 / 1.1)` is `4.54545454545455` in VB6. The Double itself is 4.5454545454545449…, which rounds to `4.54545454545454`. So how does VB6 come to its 15 digits?

**The probe.** 3,013 Doubles, handed over as their bits, most of them chosen so that the digits after the 15th are nearly a half. `CStr` of each, beside the exact value rounded in several ways. VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run on the Win10 guest, unelevated, on 2026-12-26 (hexide-vb6). The two builds gave the same.

| The rule | Rows it fits, of 3,013 |
|---|---|
| the exact value, rounded once to 15 digits | 2,976 |
| first to 16 digits, then to 15 | 2,486 |
| **first to 17 digits, then to 15, half up both times** | **3,009** |
| first to 18 digits, then to 15 | 2,985 |

- **So a Double whose digits after the 15th are 495 to 499 is rounded up.** (discriminating: 37 rows go up though the exact value is under the half)
- **The four rows that don't fit** have 1.594871794871794978…, 0.121734573787806499289…, 255.645454545454498… and 238.145454545454498…: the 17-digit step should make a 50 of the last two digits and VB6 rounds down all the same. (no rule fits; VB6's own 17 digits are probably not exact there, reasoned, not checked)

**How often it shows:** by this rule in 498 of 100,000 random Doubles, 29 of the 10,000 quotients of whole numbers from 1 to 100 (`15 / 31`, `20 / 89`), and `5 / 1.1`.

`Print #`, `&` and `Debug.Print` were not compared beside `CStr` over these rows. In nine quotients `Print #` gave the same text as `CStr`.

**Not measured:** a Single's seven digits; numbers written with an `E`; `Str$` and `Format$`.
