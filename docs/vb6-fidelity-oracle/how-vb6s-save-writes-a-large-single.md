## How VB6's save writes a large Single: exponent form above 99999, with the digits a six-digit format prints (2026-12-08, #6570, IDE, SP6)

**Asked because** HexIDE re-saves a RichTextBox's `RightMargin = 1e7` as `10000000` and `2.00000e5` as `200000`
(#6570). The ProgressBar's rule from #5838 covers small values and values from 1,000,000 up:
[How VB6's save writes a fractional or large Max](in-box-controls-the-progressbar.md#how-vb6s-save-writes-a-fractional-or-large-max-2026-11-28-5838-ide-sp6).
It left 100,000 to 1,000,000 unmeasured.

**The probe.** VB6 SP6's IDE (VB6.EXE 6.00.9782, English), a fresh vb6.exe for each case, the project loaded from disk.
- **The form:** `Form1` held Command1 and a `RichTextLib.RichTextBox` (RICHTX32.OCX 1.2, `_Version = 393217`) whose
  block ended with `RightMargin` as the table gives it, with no `TextRTF` line. That's 31 cases.
- **Two more cases:** the same rig with an `MSComctlLib.ProgressBar` whose `Max` varied.
- **The steps:** Command1 was copied and pasted, only to give the form something to save. Then Ctrl+S, and the saved
  file was read.
- **The Single's exact value** is given where the text isn't exact, since that's what VB6 formats.

| `RightMargin` as read | VB6 wrote |
|---|---|
| `1234.56`, `10000.5`, `12345.5`, `50000.5`, `90000.5`, `95000.5`, `99990.5`, `99995.5`, `99998.5`, `99999` | unchanged |
| `99999.01` (99999.0078125) | `9.9999e4` |
| `99999.1` (99999.1015625) | `9.99991e4` |
| `99999.2` (99999.203125) | `9.99992e4` |
| `99999.4` (99999.3984375) | `9.99994e4` |
| `99999.5` | `9.99995e4` |
| `99999.9` (99999.8984375) | `9.99999e4` |
| `100000` | `1.00000e5` |
| `123456` | `1.23456e5` |
| `123456.7` (123456.703125) | `1.23457e5` |
| `150000` | `1.50000e5` |
| `200000`, `2.00000e5` | `2.00000e5` |
| `300000` | `3.00000e5` |
| `999999` | `9.99999e5` |
| `999999.7` (999999.6875) | `1e6` |
| `1000000` | `1e6` |
| `1234567` | `1.23457e6` |
| `1500000` | `1.5e6` |
| `10000000`, `1e7` | `1e7` |
| `20000000` | `2e7` |

| A ProgressBar's `Max` as read | VB6 wrote |
|---|---|
| `100000` | `1.00000e5` |
| `99999.5` | `9.99995e4` |

**The rule these rows fit:**
1. **Notation:** fixed from 0.001 up to 99999, as #5838 found at the small end. Above 99999, exponent form: 99998.5
   and 99999 stay fixed, while 99999.0078125, the next Single up, doesn't.
2. **In exponent form, the digits are the ones a six-significant-digit general format (C's `%g`) prints:**
   - **Fixed output, from 99999 to under 999999.5:** `%g` prints the value fixed, and VB6 moves the decimal point to
     after the first digit, keeping every digit `%g` printed.
     - 99999.0078125 prints `99999`, so `9.9999e4`.
     - 100000 prints `100000`, so `1.00000e5`.
     - 99999.1 prints `99999.1`, so `9.99991e4`.
   - **Exponent output, from 999999.5 up:** `%g` prints exponent form with trailing zeros dropped, and VB6 keeps that
     mantissa: `1e6`, `1.5e6`, `1.23457e6`.
3. **Exponent:** written lowercase, with no plus sign or leading zeros.

**What was overturned, by this page's own first draft:**
- **The first draft said** the notation follows the value rounded to five significant digits, with five decimals kept
  only from 100,000 to 1,000,000.
- **It was wrong:** 99999.2 rounds to 99999 at five digits, not 100,000, yet VB6 writes it in exponent form. Lane B
  caught it in #6570's first run, before any code was written.
- **The boundary rows** 99999.01, 99999.1, 99998.5, 99995.5, 99990.5 and 95000.5 were measured after that, and fit
  the rule above.
- **The kept zeros** that the draft couldn't explain are just the digits `%g` prints for a whole number.

**Also:**
- **A ProgressBar's `Max` follows the same rule** (two rows), so it isn't the RichTextBox's own. Both are Singles.
- **#5838's account needs a correction:** "fixed otherwise" below 1,000,000 holds only up to 99999.
- **The small side fits the same reading.** #5838's 0.00015 is `%g`'s `0.00015`, written `1.5e-4`.

**Not measured:**
- a value between 99999 and 99999.0078125, which a Single can't hold;
- negative values;
- the small side near its threshold, such as 0.00099999;
- a Double property.

**In HexIDE,** read at main `2c3e21a7f`, not run:
- **The RichTextBox:** its `RightMargin` is written as a Double, in plain digits (`RichTextBoxPersistence`), which is
  #6570's report.
- **A Single:** written by `VbFrmFormatSerializer.FormatSingle`, which writes fixed form for every exponent below 6. So
  a ProgressBar's `Max = 100000` is saved as `100000`, where VB6 writes `1.00000e5`.
