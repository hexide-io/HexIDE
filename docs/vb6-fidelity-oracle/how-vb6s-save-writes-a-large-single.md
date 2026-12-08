## How VB6's save writes a large Single: the notation follows five digits, the mantissa six (2026-12-08, #6570, IDE, SP6)

**Asked because** HexIDE re-saves a RichTextBox's `RightMargin = 1e7` as `10000000` and `2.00000e5` as `200000`
(#6570). The ProgressBar's rule from #5838 covers small values and values from 1,000,000 up:
[How VB6's save writes a fractional or large Max](in-box-controls-the-progressbar.md#how-vb6s-save-writes-a-fractional-or-large-max-2026-11-28-5838-ide-sp6).
It left 100,000 to 1,000,000 unmeasured.

**The probe.** VB6 SP6's IDE (VB6.EXE 6.00.9782, English), a fresh vb6.exe for each case, the project loaded from disk.
- **The form:** `Form1` held Command1 and a `RichTextLib.RichTextBox` (RICHTX32.OCX 1.2, `_Version = 393217`) whose
  block ended with `RightMargin` as the table gives it, with no `TextRTF` line.
- **Two more cases:** the same rig with an `MSComctlLib.ProgressBar` whose `Max` varied.
- **The steps:** Command1 was copied and pasted, only to give the form something to save. Then Ctrl+S, and the saved
  file was read.

| `RightMargin` as read | VB6 wrote |
|---|---|
| `1234.56`, `10000.5`, `12345.5`, `50000.5`, `90000.5`, `99999` | unchanged |
| `99999.2` | `9.99992e4` |
| `99999.4` | `9.99994e4` |
| `99999.5` | `9.99995e4` |
| `99999.9` | `9.99999e4` |
| `100000` | `1.00000e5` |
| `123456` | `1.23456e5` |
| `123456.7` | `1.23457e5` |
| `150000` | `1.50000e5` |
| `200000`, `2.00000e5` | `2.00000e5` |
| `300000` | `3.00000e5` |
| `999999` | `9.99999e5` |
| `999999.7` | `1e6` |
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
1. **Notation:** round the value to five significant digits.
   - Below 100,000, write it fixed: 90000.5 stays, and so does 99999.
   - From 100,000 up, use exponent form. 99999.2 rounds to 100,000 at five digits, so it takes exponent form,
     though its own exponent is 4.
2. **Mantissa:** six significant digits, as #5838 measured.
   - Where the five-digit rounding is under 1,000,000, the mantissa keeps all five decimals, trailing zeros included:
     `1.00000e5`, `1.50000e5`.
   - From 1,000,000 up, trailing zeros go, as #5838 found: `1e6`, `1.5e6`, `1.23457e6`.
3. **Exponent:** the six-digit mantissa's own exponent, written lowercase with no sign or leading zeros: `9.99992e4`.

**Resisted explanation:** why the mantissa keeps its zeros only between 100,000 and 1,000,000. The rows show it; no
rule I'd defend says why.

**Also:**
- **A ProgressBar's `Max` follows the same rule** (two rows), so it isn't the RichTextBox's own. Both are Singles.
- **#5838's account needs a correction:** "fixed otherwise" below 1,000,000 holds only below 100,000 at five digits.

**Not measured:**
- negative values;
- the small side near its threshold, such as 0.00099999;
- a Double property.

**In HexIDE,** read at main `2c3e21a7f`, not run:
- **The RichTextBox:** its `RightMargin` is written as a Double, in plain digits (`RichTextBoxPersistence`), which is
  #6570's report.
- **A Single:** written by `VbFrmFormatSerializer.FormatSingle`, which writes fixed form for every exponent below 6. So
  a ProgressBar's `Max = 100000` is saved as `100000`, where VB6 writes `1.00000e5`.
