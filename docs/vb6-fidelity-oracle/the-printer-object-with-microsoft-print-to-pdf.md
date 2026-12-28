## The Printer object, with Microsoft Print to PDF (2026-12-16, #7109, `/make`, native and p-code, SP6)

**The question.** #7109's design writes each `Printer` document as a PDF, and takes the Printer's metrics and defaults
from Microsoft Print to PDF as VB6 reports them. It names 17 rows to measure. Rows 1 to 8, 11 and 13 gate its first two
slices: every default, where the page's corners are, `TextWidth` on the Printer against a form, `Print`, `NewPage`,
`EndDoc`, `KillDoc`, a program ending with a document open, a face the machine lacks, and no printer installed.

**The probe.** Sub Main programs, built native and p-code with `/make` by VB6 SP6, run on the oracle guest's console.
Each logged every value with its `TypeName` and `Err.Number` under `On Error Resume Next`. Native and p-code logged the
same lines in every program, apart from how long a wait for the spooler took.
- **The guest's printers:** Microsoft Print to PDF (the default), Microsoft XPS Document Writer and Fax, each on its
  installed port: `PORTPROMPT:` for the first two, `SHRFAX:` for Fax.
- **Paper:** the user's own printing preferences for Microsoft Print to PDF held A4, and the printer's global default
  Letter. VB6 followed the user's preferences: setting the global default to Letter changed no value VB6 read. The
  Letter rows were measured with the user's preferences removed, and those were put back afterwards.
- **Reading the output:** for the rows that print, the printer's port was a local file for the run. Each program waited
  for the spooler to finish the file and kept it. The rows' positions come from each PDF's page content, decompressed
  and read by a small reader written for this sitting, with glyph positions from the embedded fonts' widths.
- **Row 6's prompt question** ran on `PORTPROMPT:`, as installed, with the console's windows listed while the program
  ran.

### Row 1: every value before any output

| Member | A4 (the user's preferences) | Letter |
|---|---|---|
| `ScaleMode`, `ScaleLeft`, `ScaleTop` | Integer 1; Single 0, 0 | the same |
| `ScaleWidth`, `ScaleHeight` | Single 11906, 16838 | Single 12240, 15840 |
| `Width`, `Height` | **Long** 11906, 16838 | Long 12240, 15840 |
| `TwipsPerPixelX`, `TwipsPerPixelY` | Single 2.4, 2.4 | the same |
| `CurrentX`, `CurrentY`, `Page` | Single 0, 0; Integer 1 | the same |
| `Font.Name`, `Font.Size` | "Arial"; **Currency 8.28** | the same |
| `FontName`, `FontSize` | "Arial"; Single 8.28 | the same |
| `Font.Bold`, `Font.Italic`, `Font.Charset`, `Font.Weight` | False, False, 0, 400 | the same |
| `FontBold`, `FontItalic`, `FontUnderline`, `FontStrikethru` | False each | the same |
| `ForeColor`, `FillColor`, `FillStyle` | Long 0, Long 0, Integer 1 | the same |
| `DrawWidth`, `DrawStyle`, `DrawMode`, `FontTransparent` | 1, 0, 13, True | the same |
| `Orientation`, `PaperSize`, `Copies` | 1, **9**, 1 | 1, **1**, 1 |
| `ColorMode`, `Duplex`, `PrintQuality`, `PaperBin` | 2, **0**, 600, 15 | the same |
| `Zoom`, `TrackDefault` | Long 0, True | the same |
| `DeviceName` | "Microsoft Print to PDF" | the same |
| `DriverName`, `Port` | **"winspool"**, **"Ne01:"** | the same |
| `Printers.Count` | **4** | 4 |
| `TypeName(Printer)` | "Printer" | the same |

- **`Duplex` read 0**, not `vbPRDPSimplex` (1). The user's preferences held 1 in their `dmDuplex`, but their `dmFields`,
  0x00012F03, doesn't include `DM_DUPLEX` (0x1000). Reasoned, not checked: VB6 may read 0 for a field the DEVMODE
  doesn't flag.
- **`Port` read "Ne01:", not the printer's port `PORTPROMPT:`,** and `DriverName` "winspool". Those are the two fields
  of the user's `Devices` entry for the printer, `winspool,Ne01:`.
- **`Printers.Count` was 4 with three printers installed.** The fourth, `Printers(1)`, was "Microsoft Print to PDF
  (redirected 2)" on port `TS001`, with `PaperSize` and `Orientation` 0: a stale `Devices` entry left by a remote
  session. `Printers(0)` to `Printers(3)` were the user's four `Devices` entries, in their order.
- **The default font read 8.28.** The sizes the Printer reads back are row 3's.

### Row 2: where the page's corners are

`GetDeviceCaps` on `Printer.hDC`, A4: `HORZRES` 4961, `VERTRES` 7016, `LOGPIXELSX` and `LOGPIXELSY` 600,
`PHYSICALWIDTH` 4961, `PHYSICALHEIGHT` 7016, `PHYSICALOFFSETX` and `PHYSICALOFFSETY` 0. Letter: 5100, 6600, 600, 600,
5100, 6600, 0, 0. So the printable area is the whole sheet. `ScaleWidth` and `ScaleHeight` are `HORZRES` and `VERTRES`
times 2.4: 11906.4 and 16838.4 read as 11906 and 16838, and Letter's 12240 and 15840 are exact (scope: the rows above).

Each PDF page draws in units of 1/96 inch from the sheet's top-left corner, with y down: its content stream starts with
`0.75 0 0 -0.75 0 <page height> cm`. The MediaBox was 595.32 by 841.92 points on A4, and 612 by 792 on Letter.

| Statement | A4 | Letter |
|---|---|---|
| `Printer.PSet (0, 0)` | a filled square at (0, 0), 0.16 units a side: one 1/600-inch dot at the sheet's corner | the same |
| `Printer.PSet (ScaleWidth - 1, ScaleHeight - 1)` | a dot at (793.6, 1122.4) units: device pixel (4960, 7015), the last one | **nothing on the page** |
| `CurrentX`, `CurrentY` after it | 11905, 16837 | 12239, 15839 |
| `Print "Hello";` after `CurrentX = 1440`, `CurrentY = 1440`, Arial 10 | glyphs from x 1440 twips, baseline at y 1620 | the same position |

**On Letter the far corner's dot fell off the page.** 12239 twips is 5099.58 device pixels and 15839 is 6599.58. Both
round to the first pixel past the page, 5100 and 6600, where A4's 4960.42 and 7015.42 round to the last pixel inside it
(discriminating: `Printer.PSet (ScaleWidth - 1, ScaleHeight - 1)`; rules out truncating to a whole pixel, which would
have put Letter's dot at (5099, 6599)). On Letter the PDF's font size for "Hello" was 10.061 points, against 10.08 on
A4, while `TextWidth`, `TextHeight` and the glyphs' place were the same (no rule fits).

### Row 3: `TextWidth` and `TextHeight` on the Printer and on a form

The form is a loaded, hidden Form1 in twips, at 96 dpi. Each pair is Printer, then form.

| Face and size set | `FontSize` read | `TextHeight("W")` | `TextWidth("W")` | `TextWidth("iiii")` | `TextWidth("Hello, World")` |
|---|---|---|---|---|---|
| Arial 8 | 8.04, 8.25 | 180, 210 | 158, 150 | 144, 120 | 878, 855 |
| Arial 10 | 10.08, 9.75 | 226, 240 | 199, 195 | 182, 180 | 1106, 1065 |
| Arial 12 | 12, 12 | 269, 270 | 238, 225 | 211, 240 | 1315, 1260 |
| Courier New 10 | 10.08, 9.75 | 214, 240 | 120, 120 | 480, 480 | 1440, 1440 |
| Arial 10.5 | **10.56**, 10.5 | | | | 1157, 1140 |

- **The Printer reads back a different size from a form's** for the same request, and `Font.Size` read the same as
  `FontSize` on each. At 600 dpi each size read back is a whole number of device pixels: 8.04 is 67, 10.08 is 84,
  10.56 is 88 and 12 is 100. Which whole number a request rounds to isn't nearest: 10 points is 83.3 pixels and read
  back as 84 (no rule fits).
- **Widths differ in both directions.** `TextWidth("iiii")` in Arial 12 was 211 on the Printer and 240 on the form;
  `TextWidth("W")` was 238 and 225.

### Row 4: `Print`

Arial, `FontSize = 10` (read back 10.08); `TextWidth("abc")` 326, `TextHeight` 226, `TextWidth("0")` 113. "x" is where
the PDF placed each glyph, in twips; CurrentX and CurrentY were read after each statement.

| Statement, in order | CurrentX, CurrentY after | In the PDF |
|---|---|---|
| `Print "abc"` | 0, 226 | "abc" from x 0, baseline 180 |
| `Print "abc";` | 326, 226 | |
| `Print` | 0, 451 | |
| `Print "a",` then `Print "b",` then `Print "c"` | 1243, 451; 2486, 451; 0, 677 | a at 0, b at 1243.9, c at 2485.8 |
| `Print ,` | 1243, 677 | |
| `Print Spc(5);` | 444, 902 | |
| `Print "x"; Spc(3); "y";` | 986, 902 | x at 444, y at 887.5 |
| `Print Tab(10);` | 799, 1128 | |
| `Print "z"; Tab(20); "q"` | 0, 1354 | z at 799.2, q at 1686.3 |
| `Print "abcdefghijklmnopqrstuvwxyz", "after"` | 0, 1579 | "after" at 3730.2 |
| Courier New 10: `Print "a",` then `Print "b"` | 1680, 1579; 0, 1793 | b at 1679.4 |
| Courier New 10: `Print Tab(10); "t"` | 0, 2006 | t at 1080 |

- **A zone was 1243.2 twips in Arial and 1680 in Courier New: 14 columns of 88.8 and of 120.** `Spc(5)` from the
  line's start reached 444, 5 columns, and `Tab(10)` 799.2 in Arial and 1080 in Courier New, 9 columns. That is the
  form's rule on [Print on a form](print-on-a-form-zones-columns-currentx-and-textwidth.md) (scope: the rows above).
- **`Spc(3)` after "x" moved 340 twips, not 3 columns of 88.8** (266.4): x ended at about 545, and y began at 887.5
  (no rule fits).
- **The long text's zone:** "after" began at 3730.2, three zones in, the next zone after the text's end at about 2585.

**Print past the page's bottom**, after `NewPage` and `CurrentY = ScaleHeight - 3 * TextHeight("W")`, printing
"line 1" to "line 6":

| Line | CurrentY, Page after it | In the PDF |
|---|---|---|
| line 1 to line 3 | 16385, 16610, 16836; page 2 | page 2, baselines 16339.2, 16564.8, 16790.4 |
| **line 4** | **226; page 3** | **page 3, baseline 180: the top** |
| line 5, line 6 | 451, 677; page 3 | page 3 |

**A line that wouldn't fit started a new page, and printed at its top** (discriminating: **line 4**; rules out a new
page only once CurrentY reached ScaleHeight, since line 4 started at 16836, under ScaleHeight's 16838, with
TextHeight 226). The PDF had three pages.

### Row 5: `NewPage`

| Step | Page, CurrentX, CurrentY | Font and pen |
|---|---|---|
| `Print "one"` | 1, 0, 226 | Arial 10.08, black |
| set FontSize 14, FontBold, ForeColor red, DrawWidth 3, FillStyle 0, CurrentX 500, CurrentY 700 | 1, 500, 700 | 14.04, bold, 255 |
| `NewPage` | **2, 0, 0** | **kept**: 14.04, bold, 255, DrawWidth 3, FillStyle 0 |
| `Print "two"`, then `NewPage` twice, then `Print "four"` | 2, 3, then 4 | |
| `EndDoc` | **5**, 0, 0 | 14.04, bold kept; **ForeColor 0** |

- **The PDF had four pages, and page 3 was blank:** a `NewPage` on an empty page made a page. "two" and "four" were red,
  14.04 points, at x 0.
- **`NewPage` as the first statement of a document** read Page 2, and the PDF had two pages, the first blank.

### Row 6: `EndDoc`

| Step | What happened |
|---|---|
| `EndDoc` with nothing drawn | **no error, and no file** in 10 seconds; Page 1, CurrentX and CurrentY 0 |
| `EndDoc` after only `FontSize = 14` and `CurrentX = 2000` | no error, no file; **CurrentX stayed 2000** |
| `Print "first doc";` in Arial 12, blue, then `EndDoc` | a one-page file; the text at **x 1999.2**, where CurrentX had stayed, blue |
| the state after that `EndDoc` | **Page 2**, CurrentX 0, CurrentY 0, Arial 12 kept, **ForeColor 0** |
| `Print "second doc"` | Page **1**, CurrentY 269; with `EndDoc`, a second one-page file, black, 12 points |

On `PORTPROMPT:`, as installed:
- **`EndDoc` with nothing drawn** returned with no error, and no window appeared.
- **`Print "prompted"` then `EndDoc`:** the program's own window "Save Print Output As" appeared, and the program
  never logged the line after the `Print`. **The prompt came at the first output, not at `EndDoc`.** Native and p-code
  alike were still waiting at 40 seconds and were stopped.

### Row 7: `KillDoc`

| Step | What happened |
|---|---|
| `KillDoc` before any output | no error; Page 1, CurrentX and CurrentY 0 |
| `Print "killed";` in Arial 12, blue, from CurrentX 1000, then `KillDoc` | no error and no file; Page 1, **CurrentX stayed 1548**, Arial 12 kept, **ForeColor 0** |
| `Print "kept"` then `EndDoc` | a one-page file holding only "kept", black, at **x 1548** |

### Row 8: a program ending with a document open

Each printed one line and never called `EndDoc`.

| How it ended | The document |
|---|---|
| `End` | printed: a one-page file with the line |
| Sub Main returning, with no form | printed |
| the last form unloading (`Unload Me` in its `Activate`) | printed |

The IDE's Stop wasn't measured: these were built programs.

### Row 11: a face the machine lacks

`FontName = "Hexide No Such Face"` after `FontSize = 10`:

| Face before | On the Printer | On a form |
|---|---|---|
| Arial | no error; FontName "Arial"; TextWidth("Hello, World") 1106 | **380**; FontName stays "Arial" |
| Courier New | no error; FontName **"Arial"**; 1106, Arial's | **380**; stays "Courier New", 1440 |
| Times New Roman | no error; FontName **"Arial"**; 1106 | **380**; stays "Times New Roman", 1005 |

- **The Printer took Arial for the missing face, and the form refused it** (discriminating: Courier New, Times New
  Roman; rules out the Printer keeping the face it had, which the Arial row alone couldn't tell apart).
- **The PDF agreed.** Text printed after each missing name was drawn in the font whose descriptor read Ascent 905 and
  Descent -211, the same as the Arial text's. The Courier New text's read 832 and -300, and the Times New Roman text's
  891 and -216.
- **A `StdFont` named the missing face** read its Name back as "MS Sans Serif", with no error. `Set Printer.Font` to it
  gave FontName "Arial" and `TextWidth("Hello, World")` 900, and its text printed in Arial at 8.28 points.
- **`Set Printer.Font = Nothing`** raised 380.

### Row 13: no printer installed

All three printers were removed, and every entry left in the user's `Devices` and `PrinterPorts` lists, the stale one
included. The user's default
printer setting, `Device` under `Windows`, was left naming Microsoft Print to PDF in the first run and removed in the
second. Both were put back afterwards.

| Read or call | Default setting left | Default setting removed |
|---|---|---|
| `Printers.Count` | 0 | 0 |
| `DeviceName`, `DriverName`, `Port` | **"Microsoft Print to PDF", "winspool", "Ne01:"**, no error | **484** each |
| `ScaleWidth`, `Width`, `FontName`, `TextWidth("W")` | **482** each | 482 each |
| `Page`, `Orientation` | 1, 0, no error | the same |
| `Printer.Print "no printer"` | 482, "Printer error" | the same |
| `Printer.EndDoc`, `Printer.KillDoc` | no error | the same |
| `Set Printer = Printers(0)` | 9 | 9 |

### The Printers collection, `Set Printer`, and writes

Measured for #7107's first slice, with the four `Printers` entries of row 1. `Printers(2)` is Microsoft Print to PDF,
the default. The writes went through an `Object` holding the Printer, since VB6 refuses a write to a read-only member
early-bound at compile time.

| Read, call or write | vb6.exe |
|---|---|
| `TypeName(Printers)` | **"Object"** |
| `TypeName(Printers(0))`, `VarType(Printers.Count)` | "Printer", 2 (Integer) |
| `Printers(Printers.Count)`, `Printers(-1)` | 9 |
| `Printers(1.5)`, `Printers(2.5)`, `Printers("2")`, `Printers.Item(2)` | `Printers(2)` each: the index rounded to even |
| `Printers("Microsoft Print to PDF")` | 13 |
| `Printer Is Printers(2)`; `Printers(2) Is Printers(2)` | **False; False** |
| `For Each p In Printers` | the four, in index order, each `p Is Printer` False |
| `TypeName(Printer.Font)`; `Printer.Font Is Printer.Font` | "Font"; True |
| `VarType(Printer.hDC)` | 3 (Long) |
| `Set Printer = Printers(0)` | no error: DeviceName "Microsoft XPS Document Writer", `Printer Is Printers(0)` False |
| `Set Printer = Nothing` | 91, and Printer unchanged |
| `Set Printer = f`, with `f` an Object holding Form1 | 13 |
| write `DeviceName`, `DriverName`, `Port`, `Page`, `TwipsPerPixelX` or `hDC` | 383, "'DeviceName' property is read-only" and so on; unchanged |
| write `CurrentX` 100, `CurrentY` 200, `ForeColor` vbRed, `FillColor` vbBlue, `FillStyle` 0, `DrawWidth` 2, `DrawStyle` 1, `DrawMode` 6, `FontTransparent` False, `TrackDefault` False, `ScaleMode` 3 | no error; each reads back as written |
| write `Copies` 2, `Duplex` 2, `PaperBin` 1 | **380**; unchanged: 1, 0, 15 |
| write `ColorMode` 1, `PrintQuality` -1, `Zoom` 50 | **no error, and unchanged**: 2, 600, 0 |
| write `ScaleWidth` 1000 | no error; 1000, and ScaleMode 0 |
| write `Orientation` 2, then `PaperSize` 1 | no error; 2, then 1 |
| write `Width` 10000, then `Height` 12000 | no error; **15840 and 12240**, Letter's landscape size, unchanged |
| after all those writes | ScaleWidth 1330.422, ScaleHeight 5100, Width 15840, Height 12240, Page 1 |

- **Each `Printers(i)` was a new object** (discriminating: `Printers(2) Is Printers(2)`; rules out a collection holding
  one object per printer, which would answer True). `Printer.Font` was the same object each time.
- **After the sheet turned to landscape Letter, the scale kept its size per twip** (scope: the rows above). ScaleWidth
  1000 had been set over A4's 11906 twips, and 1000 x 15840 / 11906 is 1330.42. ScaleHeight was still in ScaleMode 3's
  pixels, and 12240 twips are 5100 of them.
- Native and p-code logged the same lines, apart from the device context's value.

### Not measured here

- Rows 9, 10, 12 and 14 to 17: orientation and paper set mid-document, the rest of row 10's out-of-range values, a
  second printer chosen and set while a document is open, `PrintForm`, `ShowPrinter`, `DrawWidth` and `DrawStyle` on the
  page.
- Row 8's IDE Stop, and every row in the IDE itself: these were built programs, p-code and native.
- Why a font size reads back as the pixel count it does, and why Letter's PDF gave "Hello" a slightly smaller size.

## The Printer object, second sitting: font sizes, Print's edges and the settings (2026-12-17, #7107, `/make`, native and p-code, SP6)

**The question.** The first sitting's rows were enough for #7107's slice 2 to lay out text. The slice still refused
everything they didn't cover:
- font sizes other than five;
- `Spc` after text, and `Tab` behind the position;
- numbers and line breaks in `Print`;
- the page's right edge;
- documents whose first output draws nothing;
- the settings, rows 9, 10 and 12.

This sitting measured those. It also measured why `Page` read 1 after `EndDoc` in one program and the last page + 1 in
another.

**The probe.** The same as the first sitting's, on the same guest and printers:
- Sub Main programs, built native and p-code with `/make`;
- Microsoft Print to PDF on a local file port, with A4 paper from the user's preferences;
- Arial with `FontSize = 10` (84 device pixels) unless a row says otherwise.

Native and p-code logged the same lines in all five programs. Positions are CurrentX and CurrentY as read back. In
Arial at 10.08 points, a device pixel is 2.4 twips, a column 37 pixels and a zone 518.

### Font sizes

Each row sets `Printer.FontSize`, then reads `FontSize`, `TextHeight("W")`, `TextWidth("Hello, World")` and
`TextWidth("W")`. `Font.Size` read the same as `FontSize` in every row. The one difference was at 9.75, where `FontSize`
displayed 9.719999 and `Font.Size` 9.72.

| Set | Read | Pixels | `TextHeight("W")` | `TextWidth("Hello, World")` | `TextWidth("W")` |
|---|---|---|---|---|---|
| 6 | 6 | 50 | 137 | 667 | 120 |
| 7 | 7.08 | 59 | 158 | 775 | 139 |
| 7.5 | 7.56 | 63 | 170 | 828 | 149 |
| 8 | 8.04 | 67 | 180 | 878 | 158 |
| 8.25 | 8.28 | 69 | 185 | 900 | 163 |
| 8.5 | 8.52 | 71 | 192 | 931 | 168 |
| 9 | 9 | 75 | 199 | 994 | 180 |
| 9.25 | 9.24 | 77 | 209 | 1015 | 185 |
| 9.5 | 9.48 | 79 | 211 | 1044 | 190 |
| 9.75 | 9.72 | 81 | 218 | 1068 | 194 |
| 10 | 10.08 | 84 | 226 | 1106 | 199 |
| 10.25 | 10.32 | 86 | 230 | 1130 | 204 |
| 11 | 11.04 | 92 | 247 | 1205 | 218 |
| 11.25 | 11.28 | 94 | 250 | 1231 | 223 |
| 12 | 12 | 100 | 269 | 1315 | 238 |
| 13 | 13.08 | 109 | 293 | 1428 | 254 |
| 14 | 14.04 | 117 | 314 | 1529 | 269 |
| 15 | 15 | 125 | 334 | 1644 | 290 |
| 16 | 15.96 | 133 | 358 | 1738 | 302 |
| 18 | 18 | 150 | 403 | 1949 | 341 |
| 20 | 20.04 | 167 | 449 | 2177 | 379 |
| 22 | 21.96 | 183 | 490 | 2390 | 415 |
| 24 | 24 | 200 | 535 | 2602 | 454 |
| 26 | 26.04 | 217 | 581 | 2827 | 492 |
| 28 | 28.08 | 234 | 626 | 3048 | 530 |
| 36 | 36 | 300 | 806 | 3912 | 679 |
| 48 | 48 | 400 | 1073 | 5208 | 907 |
| 72 | 72 | 600 | 1608 | 7817 | 1358 |

In Courier New, 9 read back as 9 (`TextHeight` 192, "Hello, World" 1296), 11 as 11.04 (238, 1584), and 12 as 12 (257,
1728).

- **The size read back is always a whole number of 600-dpi pixels, but neither rounding to the nearest pixel nor
  rounding up gives which** (no rule fits).
  - **Rounded up:** 10 points is 83.33 pixels and read 84; 13 is 108.33 and read 109; 28 is 233.33 and read 234.
  - **Rounded down:** 16 is 133.33 and read 133; 22 is 183.33 and read 183; 9.25 is 77.08 and read 77.
  - The first sitting's five sizes all fitted rounding up. 9.25, 16 and 22 rule it out.
- **Every metric in the table is GDI's at the pixel size read back.** This was checked on 2026-12-17 on a Windows host,
  not on the guest, so it's a model checked against these measurements rather than a measurement. With a font of
  minus that many pixels in a memory DC:
  - `TextHeight` is `tmHeight` × 2.4.
  - `TextWidth` is `GetTextExtentPoint32W`'s extent plus the string's pairs from `GetKerningPairsW`, × 2.4, rounded.
  - All 84 values matched. "Hello, World" has one kerned pair, "Wo"; without it, each of its widths came out too wide.
  - At 10 points, bold matched in the same way.

### Bold, italic, underline and strikethrough

At 10 points:
- **`FontBold = True`:** `TextHeight("W")` 233, `TextWidth("Hello, World")` 1166, `TextWidth("W")` 190.
- **`FontItalic = True`:** 226, 1106 and 194. Italic text printed with `Print ...;` moved CurrentX by 1106, its
  `TextWidth`.
- **`FontUnderline` and `FontStrikethru`:** no error, each read back True, and `TextWidth` stayed 1106. Where the lines
  are drawn wasn't read.

### `TextWidth` and `TextHeight` of other strings

Both returned a Single on every row.

| Argument | `TextWidth` | `TextHeight` |
|---|---|---|
| `""` | 0 | 226 |
| `"a" & vbCrLf & "bbb"`, and the same with `vbCr` or `vbLf` alone | 338 | 451 |
| `vbCrLf` | 0 | 451 |
| `vbCrLf & vbCrLf` | 0 | 677 |
| `"a" & vbCrLf` | 113 | 451 |
| `vbTab` | 710 | 226 |
| `"a" & vbTab & "b"` | 823 | 226 |
| `" "` | 55 | 226 |
| `123`, `-5`, `True`, `Empty` | 338, 180, 410, 0 | 226 each |

- **Line breaks:** a break of any kind starts a new line. The width is the widest line's, and the height is one line
  per line, as on a form.
- **A tab goes to the next stop, every 8 columns (296 pixels).** In `"a" & vbTab & "b"`, "a" is 47 pixels and "b" starts
  at 296, giving 343 (discriminating: `"a" & vbTab & "b"`; rules out a tab 8 columns wide, which would give 390).
- **A value that isn't a string is measured as its text, with none of Print's spaces:** `123` as "123", `-5` as "-5" and
  `True` as "True".

### `Print`: `Spc` after text

Each row prints the text with `;`, then `Spc(n);`, on a line of its own.

| Text, its end | After `Spc(0);` | After `Spc(1);` | After `Spc(3);` |
|---|---|---|---|
| "x", 103 (43 px) | 178 (74 px, column 2) | 266 (111 px) | 444 (185 px) |
| "i", 46 (19 px) | 89 (37 px, column 1) | 178 | 355 |
| "W", 199 (83 px) | 266 (111 px, column 3) | 355 | 533 |
| "abc", 326 (136 px) | 355 (148 px, column 4) | 444 | 622 |
| "iiii", 182 (76 px) | 266 (111 px, column 3) | 355 | 533 |
| "Hello", 463 (193 px) | 533 (222 px, column 6) | 622 | 799 |

`CurrentX = 100` (42 px), then `Print Spc(2);`, went to 355 (148 px, column 4).

- **`Spc(n)` goes to the first column boundary at or after the position, then n columns further** (discriminating:
  `Spc(0)` after text, which moved; rules out n columns from where the text ended). That fits all 19 rows, where the
  text ended between 0.05 and 0.68 of a column past a boundary. The first sitting's `Spc(5)` from the line's start
  went 5 columns.

### `Print`: `Tab` behind the position, values and line breaks

- **`Tab` behind the position:** `Print "abcdefgh"; Tab(2); "x";` went to the next line, with "x" at column 2:
  CurrentX 192 (37 + 43 px). `Print Tab(5); Tab(5); "y";` stayed on its line: CurrentX 454 (148 + 41 px).
- **Values**, each printed with `;` from the line's start:
  - `5` went to 223, `TextWidth(" 5 ")`.
  - `-5` went to 235, `TextWidth("-5 ")`.
  - `True` went to 410, with no spaces.
  - `1.5` went to 391, `#1/2/2000#` to 1068 and `Null` to 350.
  - `Print 5, 6;` went to 1466: " 5 ", then the next zone (1243), then " 6 " (223).

  So the items read as `Print #` and `Debug.Print` write them (scope: the rows above).
- **Line breaks in the text:**
  - `Print "a" & vbCrLf & "bbb";` ended one line down, at CurrentX 338, "bbb"'s width.
  - `vbCr` alone and `vbLf` alone each did the same.
  - `Print "g" & vbTab & "h";` stayed on its line, at 823.

### The page's edges

- **The right edge:**
  - `CurrentX = ScaleWidth - 300`, then `Print "abcdefghij";`, ended at CurrentX 12533. That's past `ScaleWidth`'s
    11906, on the same line: no wrap.
  - `CurrentX = ScaleWidth - 1500`, then `Print "a", "b", "c";`, also ended at 12533. The zones went on past the edge,
    counted from the line's left: "c" started at 5180 px, ten zones.
- **The bottom:**
  - From CurrentY 16612.8 (6922 px), a 94-pixel line ends at 7016, the page's last pixel boundary. It printed on that
    page: CurrentY read 16838 after it, and Page was unchanged.
  - From 16615.2 (6923 px), the line went to a new page (discriminating: 6922 against 6923; a line ending exactly at
    the bottom fits).

### Documents whose first output draws nothing

Each program below printed only that first output, then called `EndDoc`.

| First output | CurrentX, CurrentY and Page after it | The PDF |
|---|---|---|
| `Print` | 0, 226, 1 | one blank page |
| `Print ,` | 1243, 0, 1 | one blank page |
| `Print Spc(3);` | 266, 0, 1 | one blank page |
| `NewPage` | 0, 0, 2 | **one** blank page |

- **Each started a document.**
- **A `NewPage` with nothing after it added no page.** In the first sitting, `NewPage` then `Print` made two pages, and
  a `NewPage` between two pages with output made a blank one.

### `Page` after `EndDoc`

| After `EndDoc` of an n-page document | `Page` |
|---|---|
| read first | **n + 1**: 2 after one page, 3 after two |
| read after `CurrentX`, `FontSize` or `TextWidth` | **1** |
| read after `DeviceName` (row 12, below) | n + 1 |
| after `KillDoc`, read first | 1 |

- The first sitting's Page 2 and 5 were read first. This sitting's first program read CurrentX first, and got 1.
- Which other members set Page back to 1 wasn't measured. Nor was a write before the read.

### `Printers(i)` objects, `Set Printer`, and a read-only write

- **A `Printers(i)` object can't print.** With `p` holding `Printers(i)`, `p.Print "via p"` raised 438, "Object doesn't
  support this property or method", and so did `p.EndDoc`. No file was written.
- **`Set Printer` doesn't make `Printer` the object assigned.** After `Set Printer = p`, `Printer Is p` was False, and
  `Printer Is Printer` was True.
- **`TwipsPerPixelY`:** writing 2 through an Object raised 383, "'TwipsPerPixelY' property is read-only", and it stayed
  2.4.

### Row 12: another printer

The guest's `Printers` listed four entries, each with `DriverName` "winspool":

| Index | Printer | `Port` |
|---|---|---|
| 0 | Microsoft XPS Document Writer | `Ne00:` |
| 1 | the stale redirected PDF printer | `TS001` |
| 2 | Microsoft Print to PDF | `Ne01:` |
| 3 | Fax | `Ne02:` |

- **What carries over.** On the PDF printer, the program set FontSize 14, Orientation 2 and CurrentX 500, then ran
  `Set Printer = Printers(0)`.
  - It raised no error. DeviceName read "Microsoft XPS Document Writer" and Port `Ne00:`.
  - **FontSize 14.04 and CurrentX 500 carried over. Orientation read 1**, with PaperSize 9, ScaleWidth 11906 and
    `TwipsPerPixelX` 2.4.
- **Setting the PDF printer back:** FontSize 14.04 and CurrentX 500, but **Orientation 1**. The 2 set on it before
  wasn't kept.
- **A `Set Printer` with a document open:**
  - After one line printed on the PDF printer, `Set Printer = Printers(0)` raised no error. **The PDF document was
    written then, one page.**
  - DeviceName then read the XPS printer, Page 2 and CurrentY 0.
  - A later `EndDoc` raised nothing and wrote nothing.

### Rows 9 and 10: the settings

**Before any output.** Each value was written through an Object holding the Printer, then read back:

| Write | Error | Read back |
|---|---|---|
| `Orientation` 3, 0 | 380 | 1 |
| `PaperSize` 999, 0 | 380 | 9 |
| `Copies` 0, -1 | 380 | 1 |
| `Copies` 1 | none | 1 |
| `Duplex` 4, **0** | 380 | 0 |
| `Duplex` 1 | none | **0** |
| `PrintQuality` 300, -4 | none | 600 |
| `PrintQuality` 0 | 380 | 600 |
| `ColorMode` 1 | none | 2 |
| `ColorMode` 3 | 380 | 2 |
| `PaperBin` **15**, 7 | 380 | 15 |
| `Zoom` 100 | none | 0 |
| `Zoom` -1 | 380 | 0 |
| `PaperSize` 11 | none | 11: ScaleWidth 8390, ScaleHeight 11906 |
| `PaperSize` 1 | none | 1: 12240 by 15840 |
| `Orientation` 2 | none | 2: 16838 by 11906 |

- **Row 9, mid-document:**
  - After output on a page, `Orientation = 2` and `PaperSize = 11` each raised **396**: "'Orientation' property cannot
    be set within a page", and the same for `PaperSize`. Nothing changed.
  - After `NewPage` and before any output, `Orientation = 2` was accepted, and ScaleWidth read 16838. That page came out
    landscape, 841.92 by 595.32 points, after a portrait page.
- **Values this driver refused or ignored:** `Duplex = 0` raised 380, while `Duplex = 1` raised nothing and read 0.
  `PaperBin = 15` raised 380, though `PaperBin` reads 15 (no rule I'd defend: probably this driver's capabilities).

### Not measured here, either

- Rows 14 to 17, and row 8's IDE Stop.
- `Page` after `EndDoc` once members other than the four above are read, or once something is written.
- A tab character in text that doesn't start at the line's left.
- Where underline and strikethrough are drawn.
- `PaperSize` set between pages.

## The Printer object, third sitting: `Page` after `EndDoc` member by member, Print's last edges and a FontSize sweep (2026-12-17, #7107, `/make`, native and p-code, SP6)

**The question.** Reviewing #7107's slice 2a turned up rules that the first two sittings didn't decide:
- which members set `Page` back to 1 after `EndDoc`;
- line breaks and tabs in text that doesn't start at the line's left;
- `Tab` and `Spc` with a column or count below their range, and a `Tab` with none;
- a position at exactly half a device pixel;
- font sizes outside the 29 measured, and sizes written back as `FontSize` read them.

**The probe.** The same harness as the second sitting's, on the same guest and printers:
- Sub Main programs, built native and p-code with `/make`;
- Microsoft Print to PDF on a local file port;
- Arial with `FontSize = 10` (84 device pixels) unless a row says otherwise.

Native and p-code logged the same lines in all four programs. Positions are CurrentX and CurrentY as read back, in
twips. In Arial at 10.08 points, a device pixel is 2.4 twips, a column 37 pixels and a zone 518, and "x" is 43 pixels
wide.

### `Page` after `EndDoc`, one member at a time

Each row printed `"x"`, a one-page document, called `EndDoc`, ran the statement under `On Error Resume Next`, then read
`Page`. Read first, `Page` read 2.

| After `EndDoc` | `Page` |
|---|---|
| nothing | 2 |
| a read of `CurrentX`, `CurrentY`, `FontName`, `FontSize`, `FontBold`, `FontItalic`, `FontUnderline`, `FontStrikethru` or `FontTransparent` | 1 |
| a read of `Font.Name`, `Font.Size`, `Font.Bold` or `Font.Weight`, or `Set fo = Printer.Font` | 1 |
| a read of `FillStyle`, `DrawWidth`, `DrawMode` or `DrawStyle` | 1 |
| a read of `ScaleMode`, `ScaleLeft`, `ScaleTop`, `ScaleWidth` or `ScaleHeight` | 1 |
| a read of `Width`, `Height`, `TwipsPerPixelX`, `TwipsPerPixelY` or `hDC` | 1 |
| `TextHeight("a")` or `TextWidth("a")` | 1 |
| a read of `ForeColor` or `FillColor` | **2** |
| a read of `Orientation`, `PaperSize`, `Copies`, `ColorMode`, `PrintQuality`, `Duplex`, `PaperBin`, `Zoom` or `TrackDefault` | **2** |
| a read of `Port`, `DriverName` or `DeviceName` | **2** |
| a write of `CurrentX`, `CurrentY`, `FontName`, `FontSize`, `FontBold`, `FontItalic` or `ForeColor` | 1 |
| a write of `Font.Name`, `Font.Size` or `Font.Bold` | 1 |
| a write of `Orientation = 1`, `Copies = 1`, `DrawWidth = 1`, `ScaleMode = 1` or `FillStyle = 1` | 1 |
| `TwipsPerPixelY = 2` or `Page = 5` through an Object: 383 | **2** |
| `KillDoc` or `EndDoc` with no document | 2 |
| `Set Printer = Printers(i)`, the PDF printer | 2 |
| `Set Printer = Printer`: 13 | 2 |

A second program held a Font object from before the document, with `Set fo = Printer.Font`:

| After `EndDoc` | `Page` |
|---|---|
| `rv = fo.Name` (read "Arial") | **2** |
| `fo.Bold = False` | **2** |
| `rv = Printer.Font.Italic` | 1 |

- **What was overturned.** The slice 2a brief, our own, reasoned that a write and any read of a font member, CurrentY,
  CurrentX or the text metrics set `Page` back, and that nothing else did. The scale, drawing and size members set it
  back too. A write refused with 383 didn't, and nor did a Font object held from before (discriminating:
  `Printer.Font.Italic`, which reads `Printer.Font` first, against `fo.Name`).
- **A pattern, not a rule.** The members that left `Page` alone are the device's names and settings and the two stored
  colours. Those are the ones that plausibly need no device context. That's reasoned, not checked.

### `Set Printer = Printer`

- **As a program's first statement:** error 13, "Type mismatch".
- **Through a variable:** `Set p = Printer`, then `Set Printer = p`, raised 13, and `Printer Is p` was True.
- **After `Set Printer = Printers(i)`:** both forms still raised 13.

So `Set Printer` accepts a `Printers(i)` object (the second sitting), and the Printer itself is a type mismatch.

### `Print`: text that doesn't start at the line's left, and positioning edges

Each statement ran on its own line, after a blank `Print` ended the one before. None raised an error.

| Statement | CurrentX after it | The line |
|---|---|---|
| `Print "ab"; "c" & vbCrLf & "dd";` | 226 (94 px) | the next |
| `Print "ab"; "c" & vbCr & "dd";` | 226 | the next |
| `Print "ab"; "c" & vbLf & "dd";` | 226 | the next |
| `Print "ab"; "c" & vbTab & "d";` | 823 (343 px) | the same |
| `Print "abcdefghijk"; "c" & vbTab & "d";` | 1534 (639 px) | the same |
| `Print "ab"; vbTab; "d";` | 823 | the same |
| `Print "ab"; vbCrLf; "d";` | 113 (47 px) | the next |
| `CurrentX = 1000`, then `Print "c" & vbTab & "d";` | 1534 | the same |
| `CurrentX = 1000`, then `Print "c" & vbCrLf & "dd";` | 226 | the next |
| `CurrentX = 1000`, then `Print vbTab & "d";` | 1534 | the same |
| `Print "ab"; Tab(0); "x";` | 103 (43 px) | the next |
| `Print Tab(0); "x";` | 103 | the same |
| `Print "ab"; Tab(-3); "x";` | 103 | the next |
| `Print "ab"; Spc(-1); "x";` | 370 (154 px) | the same |
| `Print "ab"; Tab; "x";` | 1346 (561 px) | the same |
| `Print Tab; "x";` | 1346 | the same |

- **A line break** went on at x 0 of the next line, wherever the text started: "dd" ended at its own width, 94 px.
- **A tab** went to the line's next 8-column stop, counted from the line's left, not from where the text started: "d"
  started at 296 px after "abc", and at 592 px after "abcdefghijkc" (the second stop) and after `CurrentX = 1000`
  (417 px).
- **`Tab(0)` and `Tab(-3)`** went as `Tab(1)`: to x 0, on the next line when the position was past it.
- **`Spc(-1)`** went as `Spc(0)`: to the first column boundary at or after "ab"'s 94 px, 111, then "x".
- **`Tab` with no column** went to the next zone, 518, even from x 0, as `Print ,` does.

### A position at exactly half a pixel

| Written | Pixels | Read back before output | CurrentX after `Print "x";` | So "x" started at |
|---|---|---|---|---|
| `CurrentX = 30` | 12.5 | 30 | 134 (56 px) | 13 |
| `CurrentX = 90` | 37.5 | 90 | 194 (81 px) | 38 |
| `CurrentX = 150` | 62.5 | 150 | 254 (106 px) | 63 |
| `CurrentX = 210` | 87.5 | 210 | 314 (131 px) | 88 |
| `CurrentX = 270` | 112.5 | 270 | 374 (156 px) | 113 |
| `CurrentX = 1000` | 416.67 | 1000 | 1104 (460 px) | 417 |

`CurrentY = 30`, `150` and `270`, each on a new page, read back as written before output, then 31, 151 and 271 after
`Print "x";`: pixels 13, 63 and 113.

- **Half a pixel goes up** (discriminating: 30, 150 and 270 against rounding half to even, which gives 12, 62 and 112,
  and 90 against rounding half down, which gives 37). Negative positions weren't measured.
- **A written position reads back as written** until output places it.

### `TextWidth(Null)` and the face's spelling

- `TextWidth(Null)` and `TextHeight(Null)` raised 94, "Invalid use of Null".
- `FontName = "arial"` and `"ARIAL"` read back "Arial", `"courier new"` "Courier New", and `"times new roman"` "Times
  New Roman". `Font.Name` read the same, and `Font.Name = "courier new"` did the same. An installed face reads back
  in its own spelling.

### Sizes written back as `FontSize` read them

Each of these was written to `FontSize`, then `FontSize` and `TextHeight("W")` were read: 8.28, 10.08, 9.72, 9.719999,
15.96, 7.08, 7.56, 8.04, 8.52, 9.24, 9.48, 10.32, 11.04, 11.28, 13.08, 14.04, 20.04, 21.96, 26.04 and 28.08.
- **Each read back as written,** except 9.72, which read 9.719999 as 9.75 did in the second sitting.
- **Each `TextHeight` was the size table's** for the same pixel count: 185 for 8.28, 218 for 9.72 and 9.719999, 490
  for 21.96.
- `Font.Size = 9.72` read back 9.719999 from `FontSize` too.

So every size `FontSize` reads back is a whole number of pixels, and writing it back gives that number again.

### The FontSize sweep

`FontSize` was set to every quarter point from 1 to 100, in Arial, then again in Times New Roman, and read back.
- **No size raised an error.** 1 read 0.96 (8 px), and 100 read 100.08 (834 px).
- **Both faces read back the same size at all 397.**
- **The first two sittings' 29 sizes read the same again.**
- **The nearest pixel at 363 sizes, one more at 34.** The 34: 4.25, 7, 7.25, 10, 10.25, 13, 22.25, 25, 25.25, 28,
  28.25, 31, 40.25, 43, 43.25, 46, 46.25, 49, 58.25, 61, 61.25, 64, 64.25, 67, 76.25, 79, 79.25, 82, 82.25, 85, 94.25,
  97, 97.25 and 100.
- **They fall in bands that repeat every 18 points.** Each is a size whose exact pixel count ends in .33 or .42, from
  4.25 to 13, 22.25 to 31, 40.25 to 49, and so on. Between those bands, sizes ending in .33 and .42 went to the
  nearest pixel, down: 16 read 15.96 (133 px) and 19.25 read 19.2 (160 px).
- **No rule found.** No conversion through one intermediate unit fitted. The search covered twips, himetric, 96 and
  120 dpi pixels, tenths of a millimetre, and every rational number of units per point, p/q with p below 400 and q
  up to 72, each with five rounding modes for each step. The best fitted 363 of the 397.
- **A model of the read-back:** `FontSize` reads as the pixel count × 0.12 in Single arithmetic. That gives 9.719999 at
  81 pixels and the two-decimal size at every other count read in both sittings. `Font.Size`, a Currency, reads 9.72.

### Not measured here, either

- Negative positions.
- Sizes other than quarter points, outside 1 to 100, or not written back from a read.
- Rows 14 to 17, and row 8's IDE Stop.
- A run that ends on an unhandled error with a document open.
- Where underline and strikethrough are drawn.
- `PaperSize` set between pages.

## The Printer object, fourth sitting: the settings' values, the settings mid-page and across documents, and `Set Printer` to the printer already selected (2026-12-17, #7107, `/make`, native and p-code, SP6)

**The question.** The settings (rows 9, 10 and 12) needed what the first three sittings left open:
- which values each setting accepts, on Microsoft Print to PDF and on drivers that support more;
- the settings after `EndDoc` and `KillDoc`, and across pages;
- every setting written mid-page and between pages;
- `Set Printer` to the printer already selected;
- `TrackDefault`, written.

**The probe.** The same harness as the third sitting's, with two printers added to the guest for the sitting and
removed afterwards:
- "Probe PS", on Windows' in-box Microsoft PS Class Driver;
- "Probe PCL6", on the Microsoft PCL6 Class Driver;
- both on a local file port.

Each write went through an `Object` holding the Printer, under `On Error Resume Next`, and was read back. Four
programs, each built native and p-code with `/make`. Native and p-code logged the same lines in all four.

### The values each setting accepts

Before any output, on each printer after `Set Printer = Printers(i)`:

| Setting | Microsoft Print to PDF | Probe PS and Probe PCL6 |
|---|---|---|
| `Orientation` | 1 and 2; **380** for 0, 3 and -1 | the same |
| `PaperSize` | 1, 3, 5, 6, 7, 8, 9, 11, 12 and 13; **380** for 0, -1, 2, 4, 10, 14 to 41, 256 and 999 | 1 and 9 only |
| `Copies` | 1; **380** for 2, 3, 99, 100, 999, 1000, 9999, 32767, 0 and -1 | **1 to 999, read back as written**; 380 for 1000, 9999, 32767, 0 and -1 |
| `Duplex` | 1: no error, **reads 0**; 380 for 0, 2, 3, 4 and -1 | the same |
| `PaperBin` | **380 for every value**: 1 to 16, 256, 257, 0, -1 and 32767; reads 15 | the same |
| `PrintQuality` | -4 to -1, and 1, 72, 150, 300, 600, 1200, 2400 and 32767: no error, reads 600; 380 for -5 and 0 | the same, but see below |
| `ColorMode` | 1 and 2: no error, reads 2; 380 for -1, 0 and 3 | the same, but reads 0 |
| `Zoom` | 1, 50, 75, 100, 150, 200, 400, 1000, 32767, 32768 and 100000: no error, reads 0; **380 for 0** and -1 | the same |
| `TrackDefault` | any value, as a Boolean: 5 reads True, 0 False | the same |

- **The paper sizes on Microsoft Print to PDF,** `ScaleWidth` by `ScaleHeight` in twips: 1, 12240 by 15840; 3, 15840
  by 24480; 5, 12240 by 20160; 6, 7920 by 12240; 7, 10440 by 15120; 8, 16838 by 23810; 9, 11906 by 16838; 11, 8390 by
  11906; 12, 14570 by 20635; 13, 10318 by 14570.
- **`Orientation = 2` swaps them:** A4 read 16838 by 11906, and A5 11906 by 8390.
- **The PDF's pages:** device pixels × 0.12 points, as on A4 and Letter in the first sitting. An A5 page came out 419.52
  by 595.32 points, which is 3496 by 4961 pixels, and A5 landscape 595.32 by 419.52.
- **`PrintQuality` on Probe PCL6** read 300 by default, with `TwipsPerPixelX` and `TwipsPerPixelY` 4.8. -4 read 600
  and 2.4. Every other accepted value read 300 and 4.8. On Microsoft Print to PDF and Probe PS nothing changed.
- **No printer accepted `Duplex` 2 or 3, or any `PaperBin`.** Setting both class printers to two-sided with
  `Set-PrintConfiguration` before a second run changed no row. Why isn't known: perhaps no measured driver offered a
  duplexer or a tray. That's reasoned, not checked.

### The settings across documents and pages

On Microsoft Print to PDF, the default printer, with nothing selected:
- **`EndDoc` puts the settings back.** After `Orientation = 2` and `PaperSize = 11`, a one-line document, then
  `EndDoc`: Orientation 1 and PaperSize 9, A4 portrait. The document's page was A5 landscape.
- **So does `KillDoc`,** and so did an `EndDoc` and a `KillDoc` with no document open, each after `Orientation = 2`.
- **On Probe PS too:** `Copies = 2` and `Orientation = 2` read 1 and 1 after `EndDoc`, and again after `KillDoc`.
- **What stayed:** `TrackDefault`. Each of these programs had already turned it False by writing a setting (see
  `TrackDefault`, below).
- **`NewPage` keeps them:** after `Orientation = 2`, three pages separated by `NewPage` were all A4 landscape, and
  `Orientation` read 2 after each `NewPage`.

### Writing a setting mid-page and between pages

- **Mid-page, after `Printer.Print "d1"`:** every write of `Orientation`, `PaperSize`, `Copies`, `Duplex`, `PaperBin`,
  `PrintQuality`, `ColorMode` and `Zoom` raised **396**, "'Orientation' property cannot be set within a page" and so
  on, and changed nothing.
  - That held for the value it already had (`Orientation = 1`, `PaperSize = 9`, `Copies = 1`).
  - It held for a value out of range too: `Orientation = 3`, `PaperSize = 999`, `Copies = 0`, `Duplex = 4`,
    `PrintQuality = 0`, `ColorMode = 3` and `Zoom = -1` each raised 396, not 380.
  - `TrackDefault = False` raised nothing and read False.
- **Between pages, after `NewPage` and before output:** as before any output.
  - `Orientation = 3`, `PaperSize = 999`, `Copies = 0` and `PaperBin = 15` raised 380.
  - `PaperSize = 11` was accepted. The next page came out A5, 419.52 by 595.32 points, after an A4 one.

### `Set Printer` to the printer already selected

- **Idle:** `Set Printer = Printers(i)` for Microsoft Print to PDF, while it was `Printer`, raised nothing.
  - `Orientation` 2 and `PaperSize` 11 went back to 1 and 9.
  - `FontSize` 14.04 and `CurrentX` 500 stayed.
  - On Probe PS, `Copies` 2 and `Orientation` 2 went back to 1 and 1.
- **With a document open:** after `Orientation = 2` and one `Print`, the same `Set` raised nothing and **wrote the
  document**: one page, A4 landscape.
  - Afterwards `Orientation` read 1 and `CurrentX` 0.
  - A later `EndDoc` raised nothing and wrote nothing.

### `TrackDefault`

- **It reads True at the start** (row 1), and **False after any `Set Printer = Printers(i)`**.
- **Writing a setting turns it False.** A fourth program set `TrackDefault = True` before each step on Microsoft Print
  to PDF, then read it after the step:
  - **False** after each accepted write, the same value included: `Orientation` 1 and 2, `PaperSize` 9 and 11,
    `Copies = 1` and `Duplex = 1`, and `PrintQuality = 300`, `ColorMode = 1` and `Zoom = 50`, which change nothing else.
  - **False** after `Orientation = 3` and `PaperBin = 15`, which raised 380.
  - **True** after `Copies = 2`, which raised 380 too. That's the one 380 that left it alone; no rule found.
  - **True** after a read, `FontSize = 12`, `CurrentX = 100`, `ForeColor = 255`, an empty `EndDoc` or `KillDoc`, a
    `Print`, an `Orientation = 2` that raised 396 mid-page, a `NewPage`, an `EndDoc` and a `KillDoc`.
  - **True** after `TrackDefault = True` written again.
- **True selects the default printer.** After the Probe PS rows, `TrackDefault = True` left `Printer` reading
  Microsoft Print to PDF, the default, with its own settings.
- **With the default printer already selected,** `TrackDefault = True` put `Orientation` 2 and `PaperSize` 11 back to
  1 and 9, and kept `FontSize` 14.04 and `CurrentX` 500. The settings written before it had turned it False, so it
  wasn't written while True.
- **With a document open, it ended the program.** After `TrackDefault = False`, `Orientation = 2` and one `Print`,
  `TrackDefault = True` crashed the EXE. The guest's Application log has an access violation (0xc0000005) in
  MSVBVM60.DLL. That happened native and p-code alike, with no error under `On Error Resume Next`, and no document was
  written.

### What was overturned

- **Our design kept a PDF's settings.** Decision 1 said `Copies`, `Duplex`, `PaperBin`, `PrintQuality` and `ColorMode`
  would be stored and read back. Microsoft Print to PDF ignores `PrintQuality` and `ColorMode`. On Probe PCL6,
  `PrintQuality` changes the device's resolution.
- **Our expectation that the settings last a program.** They last a document. `EndDoc`, `KillDoc` and a `Set Printer`
  put them back to the printer's own, even when no document was open.
- **A value out of range is 380, except mid-page.** There the page check comes first, and it's 396.
- **`TrackDefault` reads True at the start,** as row 1 found, but False once a program has selected a printer or
  written a setting. Our first reading of this sitting's own log had `Set Printer` alone turning it False, and said
  `TrackDefault = True` reset the settings when written while already True. The fourth program overturned both.

### What resisted explanation

- **Two values each setting reads but refuses.** `Zoom` reads 0 and `Zoom = 0` raised 380. `PaperBin` reads 15 and
  `PaperBin = 15` raised 380.
- **`Duplex = 1` was accepted, and `Duplex` still read 0.** All three printers did that.
- **Which 380s turn `TrackDefault` False.** `Orientation = 3` and `PaperBin = 15` did, and `Copies = 2` didn't.

The `Zoom`, `PaperBin` and `Duplex` rows are probably what the drivers report. That's reasoned, not checked.

### The harness

- **Windows moved the default printer.** The guest's user lets Windows make the last printer printed on the default.
  One program printed on Probe PS, and the next ran with it as the default. Those rows were measured again, with the
  runner making Microsoft Print to PDF the default before every program.
- **p-code refused one program** that wrote every value from one procedure: "Procedure too large". It was split into
  one procedure per setting.

### Not measured here, either

- A printer with a duplexer or trays: which `Duplex` and `PaperBin` values VB6 itself accepts.
- `TrackDefault = True` between pages.
- `Width` and `Height` written mid-page or after `EndDoc`.
- Rows 14 to 17, and row 8's IDE Stop.

## The Printer object, fifth sitting: `Line`, `Circle` and `PSet` on the page, and `ForeColor` after `EndDoc` (2026-12-17, #7107, `/make`, native and p-code, SP6)

**The question.** #7107's design section 4 draws `Line`, `Circle` and `PSet` on the printer's page, and rows 16 and 17
asked how `DrawWidth`, `DrawStyle` and `DrawMode` reach the PDF. A brief for that section would otherwise have to guess
the rest:
- where a coordinate lands;
- each pen's width, caps, joins and dashes;
- which colour each statement draws in;
- how a box and a circle are filled;
- what a circle, an arc and a pie become;
- the errors.

**The probe.** The same harness as the fourth sitting's, on the same guest:
- nine Sub Main programs, built native and p-code with `/make`;
- Microsoft Print to PDF on a local file port, with A4 paper from the user's preferences;
- each statement under `On Error Resume Next`, logging `Err`, `CurrentX`, `CurrentY` and `Page` after it.

One program printed on "Probe PS" instead, on Windows' in-box Microsoft PS Class Driver and a file port, added for the
run and removed afterwards, to tell VB6's part from the PDF driver's. Native and p-code logged the same lines in all
nine programs, apart from an error left by the harness's own cleanup in one. They wrote the same PDFs apart from their
creation dates.

**Reading the output.** As row 2 found, each PDF page draws in units of 1/96 inch from the sheet's top-left corner, with
y down. A unit is 15 twips, and a device pixel is 0.16 units.

### Where a drawing lands

- **Each coordinate becomes whole twips, then the nearest whole device pixel,** 2.4 twips, as text does.
  Discriminating: after `Printer.Scale (0, 0)-(100, 100)`, `Line (10, 60)-(90, 60)` ran from 79.36 to 714.40 at
  y 673.60 units. Those are device pixels 496, 4465 and 4210. In whole twips the points are 1191, 10715 and 10103, or
  496.25, 4464.58 and 4209.58 pixels, so 4465 rules out truncating.
- **Both ends are drawn.** The path runs from the first point to the second, exactly, with round caps.
- **`ScaleMode` 3 and 6** map as on a form. At `ScaleMode = 3`, `ScaleWidth` and `ScaleHeight` read 4960.833 and
  7015.833, and `Line (600, 600)-(1800, 600)` ran from 96 to 288 units. At `ScaleMode = 6` they read 210.0088 and
  297.0039, and `Line (25.4, 101.6)-(76.2, 101.6)` ran from 96 to 288 units at y 384.
- **Off the page:**
  - a line partly off it is held clipped to the sheet: `Line (-1440, 14400)-(1440, 14400)` was stroked from -96 to 96
    units inside a clipping rectangle from 0;
  - a line wholly off it, `Line (20000, 20000)-(21440, 20000)`, put nothing in the PDF;
  - neither raised an error.
- **`CurrentX` and `CurrentY` after each statement:**
  - after a `Line` or a box, the second point;
  - after `PSet`, the point;
  - after `Circle`, the centre;
  - after `Line -Step(1440, 0)` from (1440, 7920), (2880, 7920);
  - after `Line Step(720, 0)-Step(1440, 720)` from there, (5040, 8640);
  - after `EndDoc`, 0 and 0.

  Positions are kept in whole twips, as #988 found on a form: after the scaled line above, `CurrentX` read 89.99664,
  which is 10715 twips at 119.06 twips a unit.

### `DrawWidth` (row 16)

| `DrawWidth` | `Line` | `Line ..., , B` | `PSet` |
|---|---|---|---|
| 1 | a stroke 0.5 units wide, round caps and joins | 0.5, round joins | a filled square 0.16 a side at the pixel, as in row 2 |
| 2 | 0.32 | | a round dot: a stroke 0.32 wide from the pixel to 0.16 below it, with round caps |
| 3 | 0.48 | | |
| 10 | 1.6 | 1.6, **mitred joins** | the same dot, 1.6 wide |

- **From 2 up, the width is `DrawWidth` device pixels,** 0.16 units each. That held for horizontal, vertical and
  diagonal lines, and for a circle at 10. **`DrawWidth = 1` is wider than 2:** 0.5 units.
- **Errors:** `DrawWidth = 0` and `-1` raised 380 and left it 1. 32767 was accepted, and 32768 raised 6.

### `DrawStyle` (row 17)

At `DrawWidth = 1`, each line and box stroked 0.5 wide with round caps and joins:

| `DrawStyle` | The PDF's dash array, in units, phase 0 |
|---|---|
| 0 | none: solid |
| 1 | `[3 1]` |
| 2 | `[0.5 0.5]` |
| 3 | `[1.5 1]` |
| 4 | `[1.5 0.5]` |
| 5 | **nothing drawn** |
| 6 | none: solid |

- **A `B` box takes the same dashes,** and so did a circle at `DrawStyle = 2`.
- **A box's outline starts at the second point's x and the first point's y, and runs towards the first point:**
  (x2, y1), (x1, y1), (x1, y2), (x2, y2), then closed. So its dashes start at the top right corner and run left along
  the top edge. `Line (1440, 5040)-(2880, 5760), , B` at `DrawStyle = 1` was `[3 1] 0 d` along (192, 336), (96, 336),
  (96, 384) and (192, 384) units, then `h`. Boxes at `DrawWidth = 10`, and the inset box below, start the same way.
  - `BF`'s fill runs the other way, from the inner first corner: (96.16, 384.16), (192, 384.16), (192, 432),
    (96.16, 432).
  - Every box measured had its first point at the top left. So whether the outline starts at the second point's x or
    at the right edge is open.
  - Read again on 2026-12-18 from the same runs' PDFs.
- **Above `DrawWidth = 1`, `DrawStyle` 1 to 4 draw solid,** and `DrawWidth` keeps its value. Measured at 2 and 10.
- **`DrawStyle = 5` set `DrawWidth` back to 1** when it was 10, read back straight after the write, and drew nothing.
- **At `DrawStyle = 5`, a line and a box still move `CurrentX` and `CurrentY` to the second point,** natively and as
  p-code alike. Nothing is drawn, but the position moves as it does for a visible pen:
  - `Line (1440, 3840)-(7200, 3840)` on the second page logged `CurrentX=7200 CurrentY=3840`;
  - `Line (1440, 7200)-(2880, 7920), , B`, after `DrawWidth = 10` then `DrawStyle = 5`, logged `CurrentX=2880
    CurrentY=7920`. Its log calls it "ds5 dw10", but `DrawStyle = 5` had already set `DrawWidth` back to 1;
  - in another program, `Line (3600, 1440)-(5040, 2160), , B` logged `CurrentX=5040 CurrentY=2160`, straight after
    `DrawStyle = 5` read back `DrawWidth=1 DrawStyle=5`.

  None raised an error. Written down on 2026-12-21 from the same runs' logs. HexIDE's printer follows them, since
  #7472.
- **`DrawStyle = 6` at `DrawWidth = 10` draws a box inside its bounds.** `Line (3600, 2880)-(5040, 3600), , B`, from
  (240, 192) to (336, 240) units, was stroked along (240.8, 192.8) to (335.2, 239.2): half the 1.6 width inside, with
  mitred joins. A line at `DrawStyle = 6` was drawn as at 0.
- **At `DrawWidth = 1`, `DrawStyle = 6` draws a box as at 0, with no inset.** In the same program, after
  `DrawStyle = 5` had set `DrawWidth` back to 1, `DrawStyle = 6` logged `DrawWidth=1 DrawStyle=6`. Then
  `Line (5760, 1440)-(7200, 2160), , B` was stroked along its bounds, (384, 96) to (480, 144) units, 0.5 wide with
  round joins. The `DrawWidth = 10` box above is that program's next box but one, after `DrawWidth = 10`. Read again on
  2026-12-18 from the same PDFs.
  - **Our own first reading** took another program's box, labelled "ds6 dw10" in its log, as `DrawWidth = 10` without
    an inset. That program set `DrawWidth = 10`, then `DrawStyle = 5`, which set it back to 1, then `DrawStyle = 6`. Its
    box was drawn at 0.5, along its bounds, as in the row above.
- **Errors:** `DrawStyle = 7` and `-1` raised 380 and left it 0.

### Colour

With `ForeColor` red, and no colour argument:

| Statement | Colour in the PDF |
|---|---|
| `Line` | **black** |
| `Line ..., , B` | the outline in `ForeColor` |
| `Line ..., , BF` | the fill and the outline in `ForeColor` |
| `PSet` at `DrawWidth = 1` | `ForeColor` |
| `PSet` at `DrawWidth = 10` | **black** |
| `Circle` | **black** |
| `Print` | `ForeColor` |

- **`Line`, `Circle` and a thick `PSet` drew black whatever `ForeColor` was.** That held for red, blue and green, with
  `ForeColor` written:
  - before the document's first output;
  - after a `Print`;
  - before `DrawWidth = 2` and back to 1;
  - in a second document;
  - after `Set Printer = Printers(i)`.
- **It's VB6's, not the PDF driver's.** On Probe PS the same program wrote `0 0 0 rgb` for a `Line` with no argument,
  a green argument's colour for one with it, and `1 0 0 rgb` for a red `ForeColor`'s `B` box.
- **What VB6's documentation says is not what VB6 does.** The documentation has `Line` and `Circle` use `ForeColor` when
  the colour is left out. On the printer they drew black. #7107 prints black as VB6 does (the supervisor, 2026-12-17):
  a printed page is the program's output, which must match, and a report's author designed around what VB6 printed.
- **A colour argument draws in that colour:** `Line`, `BF` and `Circle` measured. `ForeColor` kept its value, and the
  next statement without an argument drew black again.

### Fills

- **`BF`** filled the rectangle from one device pixel inside the first corner to the second corner, then stroked its
  outline at the pen's width, both in the same colour. `Line (5760, 6480)-(7200, 7200), RGB(255, 0, 0), BF` filled
  (384.16, 432.16) to (480, 480) units, then stroked (384, 432) to (480, 480).
- **`B` with `FillStyle = 0`** filled the same rectangle with `FillColor`, then stroked the outline in `ForeColor`.
- **`Circle` with `FillStyle = 0`** was one path, filled with `FillColor` and stroked black, with `B*`: an even-odd fill,
  then the stroke.
- **`FillStyle` 2 to 7** filled the same rectangle with a tiling pattern whose cell draws an image. The cells were 1 by
  6, 6 by 1, 9 by 9, 9 by 9, 6 by 6 and 9 by 9 units, in that order. The images weren't decoded.
- **Errors:** `FillStyle = 8` and `-1` raised 380 and left it 1.

### `DrawMode` (row 17)

- **`DrawMode` 6 (Invert) and 7 (Xor) put the same strokes in the PDF as 13 (Copy Pen).** That held for the black pen
  over a black `BF` box and over white paper, at `DrawWidth` 1 and 10, and for a blue colour argument over white. The
  raster operation doesn't reach the PDF.
- **Errors:** `DrawMode = 0` and `17` raised 380 and left it 13.

### `Circle`

- **A circle is four Bézier curves,** starting at angle 0, the rightmost point. They run counter-clockwise on the sheet,
  up first, with control points 0.552 r along the tangents: 26.50 for a radius of 48 units.
- **Aspect:** at 0.5 the x radius was r and the y radius 0.5 r; at 2 the x radius was r / 2 and the y radius r.
- **An arc,** `Circle (2160, 4320), 720, , 0, 1.5707963`, was one curve from (cx + r, cy) to (cx, cy - r).
- **A pie,** `Circle (4320, 4320), 720, , -0.5, -2`, was the arc from 0.5 to 2 radians in two curves, then a line to the
  centre, closed.
- **Radius 0** was a closed path of four curves of zero length at the centre. With round caps a PDF reader draws that
  as a dot, by the PDF specification's rule for a degenerate path. That's reasoned, not rendered here.
- **The curves fill a box:** the centre plus and minus the radius, in whole twips, each edge rounded to a device pixel.
  Discriminating: after `Printer.Scale (0, 0)-(100, 100)`, `Circle (50, 75), 10` drew x radius and y radius 496.5
  pixels, with the rightmost point at device x 2977 and the centre at device y 5261.5.
  - In whole twips its centre is (5953, 12628) and its radius 1191, measured on the x scale.
  - The box's edges are twips 4762, 7144, 11437 and 13819, which round to pixels 1984, 2977, 4765 and 5758.
  - That box's centre is (2480.5, 5261.5), and each half-side is 496.5. Rounding the centre and the radius separately
    would have given whole pixels.
  The pie's start and end points were within 0.04 units of the angles' exact points.
- **Errors:** none raised by the statements above.

### `ForeColor` after `EndDoc` and `KillDoc`

| Step, after `ForeColor = RGB(255, 0, 0)` and `Print` | `ForeColor` |
|---|---|
| `EndDoc`, then read | **255** |
| read again | 255 |
| read after reading `CurrentX` | **0** |
| `EndDoc`, then read after reading `FillColor`, `Page` and `DeviceName` | 255 |
| then read after reading `DrawWidth` | 0 |
| `KillDoc`, then read | 255, and 0 after reading `CurrentX` |
| `EndDoc`, then `ForeColor = RGB(0, 0, 255)`, then read | 16711680, and still after reading `CurrentX` and after a `Print` |
| `EndDoc`, then `Print` straight away | 0 |
| `EndDoc`, then a write of `CurrentX`, `FontSize`, `DrawWidth`, `Orientation`, `FillStyle`, `Copies` or `Font.Bold`, or `TextWidth("x")`, one per document | 0, and `Page` 1 |
| `NewPage`, then read after reading `CurrentX` and `TextWidth` | 255 |
| `EndDoc`, then `Set Printer = Printers(i)`, the PDF printer, then read | 255, and `Page` 2 |
| `Set Printer = Printers(i)` with the document open, then read | 255, and `Page` 2 |
| `Set Printer = Printers(i)` from a Printer that never printed, then read | 255, and `FontSize` 12 kept |
| `Set Printer = Printers(i)` after reading `CurrentX`, no document, then read | 255 |
| no document: read after reading `CurrentX` | 255 |
| a document of lines only: `EndDoc`, then read after reading `CurrentX` | 0 |

- **After `EndDoc` or `KillDoc`, `ForeColor` reads what it was** until a member from the third sitting's `Page` table
  that sets `Page` back to 1 is used. From then on it reads 0. Writing `ForeColor` is one of those members, and the
  written value stands. The table's rows for `Set Printer` and `NewPage` leave it as it was.
- **What was overturned.** The first sitting's rows 5 to 7 read `ForeColor` 0 after `EndDoc` and `KillDoc`. Their logging
  read `Page`, `CurrentX` and `CurrentY` first, and it was the `CurrentX` read that set it to 0. Slice 2a, our own,
  sets it to 0 at `EndDoc` and `KillDoc` themselves.
- **Our own first reading of this sitting** had `Set Printer` setting `ForeColor` to 0. That program had read `DrawWidth`
  after the previous `EndDoc`, so `ForeColor` was already 0. The last program checked `Set Printer` on its own.

### What resisted explanation

- **`DrawWidth = 1`'s 0.5 units,** wider than `DrawWidth = 2`'s 0.32.
- **Why `Line`, `Circle` and a thick `PSet` ignore `ForeColor` on the printer,** while a box, `BF`, a one-pixel `PSet`
  and text use it.
- **`DrawStyle` 3 and 4's dash arrays** have two entries each, where a dash-dot needs four.

### Not measured here

- The images inside `FillStyle` 2 to 7's patterns.
- `DrawMode` values other than 6, 7 and 13.
- `PSet` with a colour argument, and `Circle` with a fill above `DrawWidth = 1`.
- `DrawStyle` 1, 3 and 4 on a circle.
- A box whose first point isn't its top left corner.
- `DrawStyle = 6` boxes at `DrawWidth` 2 to 9. Only 1 (no inset) and 10 (an inset of 0.8 units, five device pixels)
  were measured.
- Whether a `DrawStyle = 5` line or box opens a page when it is a document's first output. Each one measured ran with
  a page already open: on the second page after `NewPage`, or after a visible box. HexIDE opens one, following the
  blank `Print` under "Documents whose first output draws nothing", which is reasoned, not measured.
- Any of this on a form in the same program, or in the IDE.

## The Printer object, sixth sitting: the scale, positions and text under it, and the pen members' stored values (2026-12-18, #7107, `/make`, native and p-code, SP6)

**The question.** #7107's design task 4.2 makes the Printer's scale and pen members writable. Once `ScaleMode` can be
changed, every member that reads or takes a position or a size needs its rule in other units. The earlier sittings
measured the scale's extents and where `Line` and `Circle` land, but not:
- `ScaleMode` 2, 4, 5 and 7, and the scale's errors on the Printer;
- `CurrentX`, `CurrentY`, `TextWidth` and `TextHeight` in another scale;
- what `EndDoc`, `KillDoc`, `NewPage` and `Set Printer` do to the scale and the pen;
- the values `DrawMode`, `DrawStyle`, `FillStyle` and `FillColor` keep, and `DrawStyle = 5`'s hold on `DrawWidth`.

**The probe.** The fifth sitting's harness, on the same guest:
- nine Sub Main programs, built native and p-code with `/make`;
- Microsoft Print to PDF on a local file port, with A4 paper from the user's preferences;
- each statement under `On Error Resume Next`, logging `Err` and the members it touched.

Native and p-code logged the same lines in all nine, apart from the seconds each job took to spool.

### The scale's modes and errors

From `ScaleMode = 1`, each write read back:

| Write | `ScaleMode` | `ScaleWidth` by `ScaleHeight` |
|---|---|---|
| `ScaleMode = 0` | 0 | 11906 by 16838 |
| `ScaleMode = 2` | 2 | 595.3 by 841.9 |
| `ScaleMode = 3` | 3 | 4960.833 by 7015.833 |
| `ScaleMode = 4` | 4 | 99.21667 by 70.15833 |
| `ScaleMode = 5` | 5 | 8.268056 by 11.69306 |
| `ScaleMode = 6` | 6 | 210.0088 by 297.0039 |
| `ScaleMode = 7` | 7 | 21.00088 by 29.70039 |

- **Each is the page's 11906 by 16838 twips over a form's unit:** 20 twips a point, 120 by 240 a character, 1440 an inch,
  #990's centimetre factor (566.9286 twips) and a tenth of it, and the device pixel's 2.4. `ScaleLeft` and `ScaleTop`
  read 0 in each.
- **`ScaleMode = 0`** kept the extents it was written over: 4960.833 by 7015.833 from `ScaleMode = 3`, and 100 by 100
  from `Scale (0, 0)-(100, 100)`.
- **`ScaleLeft = 100` and `ScaleTop = 50`,** each alone from `ScaleMode = 1`, turned `ScaleMode` to 0 and kept the
  extents. With `CurrentX` 0 before it, `CurrentX` read 100 after `ScaleLeft = 100`.
- **`ScaleWidth = -1000` and `ScaleHeight = -500`** were accepted, with `ScaleMode` 0.
- **`Scale (0, 100)-(100, 0)`** read `ScaleTop` 100 and `ScaleHeight` -100.
- **`Scale` with no arguments** went back to `ScaleMode` 1 from `ScaleMode` 1 and from 3.

| Error | `Err` | Afterwards |
|---|---|---|
| `ScaleMode = 8`, from `ScaleMode` 3 | 380 | **`ScaleMode` read 8**, with `ScaleWidth` still 4960.833 |
| `ScaleMode = -1`, from 3 | 380 | **`ScaleMode` read -1**, with `ScaleWidth` still 4960.833 |
| `ScaleMode = 32768`, from 3 | 6 | 3 |
| `ScaleWidth = 0` or `ScaleHeight = 0`, from 1 | 380 | **`ScaleMode` 0**, the extents still 11906 by 16838 |
| `Scale (0, 0)-(0, 100)` or `(0, 0)-(100, 0)`, from 1 | 11 | `ScaleMode` 1, unchanged |

### Positions and text in another scale

One page for each scale. `CurrentX` and `CurrentY` were written at values that are 29.7 and 1433.7 twips in that scale.
Those were chosen because their whole twips and their direct pixel disagree:
- 29.7 twips is 12.375 device pixels, which goes to 12;
- its whole twips, 30, are 12.5 pixels, which goes up to 13 (the third sitting's half-pixel row).

1433.7 and 1434 do the same at 597.5. Then `Print "x";`, the reads, `Print "ab"; Tab(20); "y";`, and a blank `Print`:

| Scale | Written | Read back | After `Print "x";` | `TextWidth("x")`, `("W")`, `TextHeight("W")` | After `Print "ab"; Tab(20); "y";` | After a blank `Print` |
|---|---|---|---|---|---|---|
| twips | 29.7, 1433.7 | **30, 1434** | 113, 1435 | 82, 163, 185 | 1447, 1435 | 0, 1620 |
| pixels | 12.375, 597.375 | **12.5, 597.5** | **47.08333**, 597.9166 | **34.16666**, 67.91666, 77.08333 | 602.9166, 597.9166 | 0, 675 |
| inches | 0.020625, 0.995625 | 2.083333E-02, 0.9958333 | 7.847222E-02, 0.9965278 | 5.694444E-02, 0.1131944, 0.1284722 | 1.004861, 0.9965278 | 0, 1.125 |
| millimetres | 0.5238755, 25.2889 | 0.5291672, 25.29419 | 1.993196, 25.31183 | 1.44639, 2.875142, 3.263198 | 25.5235, 25.31183 | 0, 28.57503 |
| centimetres | 0.05238755, 2.52889 | 5.291672E-02, 2.529419 | 0.1993196, 2.531183 | 0.144639, 0.2875142, 0.3263198 | 2.55235, 2.531183 | 0, 2.857503 |
| points | 1.485, 71.685 | 1.5, 71.7 | 5.65, 71.75 | 4.1, 8.15, 9.25 | 72.35, 71.75 | 0, 81 |
| characters | 0.2475, 5.97375 | 0.25, 5.975 | 0.9416667, 5.979167 | 0.6833333, 1.358333, 0.7708333 | 12.05833, 5.979167 | 0, 6.75 |
| `Scale (0, 0)-(100, 100)` | 0.2494541, 8.514669 | 0.2519738, 8.516451 | 0.9491013, 8.522389 | 0.6887284, 1.369058, 1.098705 | 12.15354, 8.522389 | 0, 9.621095 |
| `Scale (100, 100)-(200, 200)` | 100.2495, 108.5147 | 100.252, 108.5164 | 100.9491, 108.5224 | 0.6887284, 1.369058, 1.098705 | **12.15353, 109.6211** | **-2.050568E-06**, 110.7198 |

On all nine pages the PDF started "x" 13 device pixels across, on a baseline 660 pixels down. That's a top at 598,
62 pixels above the baseline, which is what `CurrentY`'s 1435 twips after it say. `TextWidth` and `TextHeight` were
Singles, and `Width` read 11906 and `TwipsPerPixelX` 2.4 in every scale.

- **A written position is kept in whole twips.** Read back, it's those twips in the scale's units, plus its origin.
  Placed on the page, those twips go to the nearest pixel, half up. **Half a twip goes to even:** in twips,
  `CurrentX` and `CurrentY` written as 0.5, 1.5, 2.5, 30.5 and 31.5 read back 0, 2, 2, 30 and 32.
  - Discriminating: `CurrentX = 29.7` in twips read back 30, and "x" started at pixel 13. Kept as written, it would
    have read 29.7 and started at 12.
- **A position after output is in whole twips too:** the pixel times 2.4, rounded. Read in the scale's units, the
  rows above are those twips over the unit.
  - Discriminating: after `Print "x";` in pixels, `CurrentX` read 47.08333, which is 113 twips over 2.4. A position
    kept as a pixel would have read 47.
- **`TextWidth` and `TextHeight` are the width in whole twips over the scale's unit, with no origin.** In pixels,
  `TextWidth("x")` read 34.16666, 82 twips over 2.4, not the 34 pixels drawn. In both user scales the three values were
  the same.
- **Tab stops and line breaks are where they are in twips,** at origin 0: `Print "ab"; Tab(20); "y";` ended at
  1447 twips in every such scale.
- **With a non-zero `ScaleLeft`, `Tab` and a line break land in the scale's units, not the page's.** In
  `Scale (100, 100)-(200, 200)`, after `Print "ab"; Tab(20); "y";`, `CurrentX` read 12.15353: the twips scale's 1447
  twips, in units, without the origin. `CurrentY` moved to the next line, as if the stop were behind the position, and
  the "y" printed there isn't in the PDF. After the blank `Print`, `CurrentX` read about 0, not `ScaleLeft`'s 100. The
  next section has the rule.
- **A flipped scale,** `Scale (0, 100)-(100, 0)`, then `CurrentX = 10` and `CurrentY = 90`, read back 10.00336 and
  89.99881. "x" started 496 pixels across, on a baseline 764 down, so a top at 702. Those are 1191 and 1684 twips, from
  10 and 90 units. `TextHeight("W")` read -1.098705, and a blank `Print` took `CurrentY` down the page, to 88.89417.

### Line breaks, `NewPage` and `EndDoc` in a scale with an origin

A second program printed in scales with an origin on both axes, on one axis, and with a negative `ScaleWidth`:

| Scale, and what ran | `CurrentX`, `CurrentY` after it |
|---|---|
| `Scale (100, 100)-(200, 200)`, `CurrentX = 150`, `CurrentY = 150`, `Print "x";` | 150.6803, 150 |
| then `NewPage` | **-2.050568E-06, 2.899877E-06** |
| then `Print "y";` | 0.663529, 2.899877E-06 |
| then `EndDoc` | -2.050568E-06, 2.899877E-06 |
| then `Print "z";`, then `KillDoc` | 0.6803272, 2.899877E-06 |
| `Scale (0, 100)-(100, 200)`, `CurrentY = 150`, `Print "a"` | 0, 151.0987 |
| then `NewPage` | 0, 2.899877E-06 |
| `Scale (100, 0)-(200, 100)`, `CurrentX = 150`, `Print "d", "e";` | 153.1581, -100 |
| then `NewPage` | -2.050568E-06, 0 |
| `Scale (100, 0)-(0, 100)`, `CurrentX = 90` | 89.99664, 0 |
| then `Print "g";` | 89.23232, 0 |
| then `Print "h"`, a line break | -2.050568E-06, 1.098705 |

- **`NewPage`, `EndDoc`, a line break and `Tab` set the position in the scale's units, as `CurrentX = 0` would.** With
  an origin of 100, 0 units is 100 units left of, or above, the page's corner. The PDFs held "x", on page 1, and
  nothing after `NewPage`: "y" was printed off the page. `KillDoc` left the position as it was, as in row 7.
- **The -100** after `Print "d", "e";` is where the case before's `EndDoc` had left `CurrentY`, 0 units in
  `Scale (0, 100)-(100, 200)`: -16838 twips, which is -100 units in the new scale. "d" and "e" aren't in that PDF.
- **With a negative `ScaleWidth`,** text ran towards smaller `CurrentX`, rightwards on the page, and a line break
  went to 0 units, the page's right edge.
- **The comma's zone kept to the page,** unlike `Tab`. After `CurrentX = 150` in `Scale (100, 0)-(200, 100)`,
  `Print "d", "e";` read 153.1581: 6329 twips across, past "d" at 5953. A zone counted without the origin would have
  read below 100.
- **The noise in those zeros is a Single's.** In `Scale (100, 100)-(200, 200)`, 0 units is -11906 twips across.
  Read back as 100 + -11906 / 119.06, that's 0 with a Double and -2.050568E-06 with 119.06 held as a Single, 119.06.
  Down, it's 2.899877E-06 with 168.38 as a Single.

### Past the page's bottom, and `Print` after `NewPage` or `EndDoc`, with a `ScaleTop`

A third program wrote `CurrentX = 10` and a `CurrentY` near the page's bottom, printed four lines, then `NewPage`,
`Print "x";`, `EndDoc` and `Print "y";`:

| Scale, and `CurrentY` written | After the first line that didn't fit | After `NewPage`, then `Print "x";` | After `EndDoc`, then `Print "y";` |
|---|---|---|---|
| `Scale (0, 100)-(100, 0)`, 2 | `CurrentY` 98.9013, `Page` 2 | 2.899877E-06, then **100, `Page` 4** | 2.899877E-06, then **100, `Page` 2** |
| `Scale (0, -50)-(100, 50)`, 45 | all four fitted | -1.449938E-06, then the same, `Page` 2 | -1.449938E-06, then the same, `Page` 1 |
| `Scale (0, 100)-(100, 200)`, 199 | `CurrentY` 101.0987, `Page` 2 | 2.899877E-06, then the same, `Page` 3 | 2.899877E-06, then the same, `Page` 1 |

- **A line that doesn't fit starts the next page at its top edge, whatever the scale, and keeps `CurrentX`.** The
  flipped scale's first line to overflow ended at 98.9013, one line below 100, its top. In `Scale (0, 100)-(100, 200)`,
  the very first line didn't fit: page 1 is blank, and "line0" is at the top of page 2, 496 pixels across, where
  `CurrentX = 10` put it.
  - Discriminating: the explicit `NewPage` put `CurrentY` at 0 units (2.899877E-06), and the page break at the page's
    top (100 in the flipped scale).
  - Slice 2a, our own, starts the new page's line at x 0 (read in its code, not run). Row 4's lines, the only page
    break measured before, all started at x 0, so they couldn't tell.
- **After `NewPage` or `EndDoc`, `Print` starts at 0 units:**
  - In the flipped scale, 0 units is the page's bottom edge. So the text didn't fit, and went to the top of a new page:
    page 3 is blank and "x" is at the top of page 4. After `EndDoc`, page 1 is blank and "y" is on page 2.
  - With `ScaleTop` -50, 0 units is half way down, 8419 twips. "x" and "y" printed there.
  - With `ScaleTop` 100, 0 units is above the page. "x" and "y" aren't in the PDFs.

### A user scale's unit is a Single

`Scale (0, 0)-(100, 100)`, then positions written where a Single unit and a Double one disagree at seven digits.
Each was written at its Double value, which is the same number of twips either way:

| Written | Whole twips | Read back | A Double unit gives |
|---|---|---|---|
| `CurrentX = 0.932303` | 111 | **0.9323031** | 0.932303 |
| `CurrentX = 0.9407021` | 112 | **0.9407022** | 0.9407021 |
| `CurrentX = 0.9575004` | 114 | **0.9575005** | 0.9575004 |
| `CurrentY = 5.944887` | 1001 | **5.944886** | 5.944887 |
| `CurrentY = 5.950826` | 1002 | **5.950825** | 5.950826 |
| `CurrentY = 5.956765` | 1003 | **5.956764** | 5.956765 |
| `CurrentX = 0` and `CurrentY = 0` in `Scale (100, 100)-(200, 200)` | -11906, -16838 | **-2.050568E-06, 2.899877E-06** | 0, 0 |

- **The twips per unit is the page's twips over the extent, rounded to a Single:** 11906 / 100 is 119.06, held as
  119.0599975585938. Every read in this section's user scales matches that.
- **The pixel's 2.4 is a Single too,** as `TwipsPerPixelX` reads. Discriminating: in `ScaleMode = 3`, `TextWidth("x")`
  read 34.16666, `TextHeight("W")` 77.08333, and `CurrentX` after `Print "ab"; Tab(20); "y";` 602.9166. 82, 185 and 1447 twips over a Double 2.4 give
  34.16667, 77.08334 and 602.9167.
- **The millimetre is not rounded to a Single:** 185 twips read 3.263198, which #990's centimetre factor over 10 gives.
  Rounded to a Single, that unit gives 3.263197.

### The scale and the pen across documents

Each case set `Scale (100, 100)-(200, 200)`, `DrawWidth = 3`, `DrawStyle = 2`, `DrawMode = 6`, `FillStyle = 0` and
`FillColor` blue, then:
- `EndDoc` after output;
- `EndDoc` with nothing printed;
- `KillDoc` after output;
- `KillDoc` with nothing printed;
- `NewPage` after output;
- `Set Printer` to the printer already selected, idle;
- `Set Printer` to it with a document open.

**After each, every value read as it was set:** `ScaleMode` 0, `ScaleLeft` and `ScaleTop` 100, `ScaleWidth` and
`ScaleHeight` 100, and the pen. `ScaleMode = 3` was kept across `EndDoc` too. The fifth sitting's run 6 had found the
same for `DrawWidth`, `DrawStyle`, `FillStyle` and `FillColor` across `EndDoc`.

### The pen members' values

With no document open:

| Write | `Err` | Read back |
|---|---|---|
| `DrawMode` 1, 4, 6, 7, 11, 16 | 0 | each as written |
| `FillStyle` 0, 2, 5, 7 | 0 | each as written |
| `DrawStyle` 1, 2, 3, 4, 6 at `DrawWidth = 10` | 0 | each as written, and `DrawWidth` 10 |
| `DrawStyle = 5` at `DrawWidth` 1 or 10 | 0 | 5, and `DrawWidth` **1** |
| then `DrawWidth` 10, 32767 or 1 | 0 | **`DrawWidth` still 1** |
| then `DrawWidth` 0 or -1 | 380 | `DrawWidth` 1 |
| then `DrawStyle = 0` | 0 | `DrawWidth` still 1 |
| `DrawWidth = 2.5` | 0 | 2 |
| `FillColor` &HFFFFFF, `RGB(0, 0, 255)` | 0 | 16777215, 16711680 |
| `FillColor` &H1000000 | 0 | 16777216 |
| `FillColor` &H80000000, &H80000005, &H80000018 | 0 | -2147483648, -2147483643, -2147483624 |
| `FillColor` -1, -2, &HFF000000, &H7FFFFFFF | 380 | unchanged |

### Errors after `EndDoc`, and `Page`

The third sitting found that after `EndDoc`, using the device context sets `Page` back to 1, and the fifth found that
it sets `ForeColor` to 0. Each row below printed a line in red, ran `EndDoc`, then the statement:

| Statement | `Err` | `ForeColor`, `Page` |
|---|---|---|
| `Scale (0, 0)-(100, 100)`, `Scale`, `ScaleMode = 3` | 0 | 0, 1 |
| `ScaleWidth = 0`, `ScaleHeight = 0`, `DrawWidth = 0`, `DrawMode = 0` | 380 | **0, 1** |
| `Scale (0, 0)-(0, 100)` | 11 | **0, 1** |
| `DrawStyle = 7`, `FillStyle = 8`, `FillColor = -1` | 380 | **255, 2** |
| `DrawWidth = 32768` | 6 | 255, 2 |

### What was overturned

- **"A written position reads back as written until output places it"** (the third sitting) held because every value
  written there was whole twips. `CurrentX = 29.7` reads 30. Slice 2a, our own, keeps the value as written and places
  it at pixel 12, where VB6 places it at 13.

### What resisted explanation

- **`ScaleMode = 8` and `-1` raise 380 and still read back as written,** while the extents stay those of the mode
  before.
- **`ScaleWidth = 0` and `ScaleHeight = 0` raise 380 and still turn `ScaleMode` to 0.**
- **Which errors use the device context after `EndDoc`:** `DrawWidth`'s, `DrawMode`'s and the scale's did, and
  `DrawStyle`'s, `FillStyle`'s and `FillColor`'s didn't. No rule found.

### Not measured here

- What `FillColor` &H1000000 or a system colour fills with.
- `ScaleX` and `ScaleY` on the Printer.
- Any of this on a form, or in the IDE.

## The Printer's columns and zones from inside a column (2026-12-25, #989, `/make`, native and p-code, SP6, Windows 10)

**The question.** On a form a started column counts as a whole one, so from the last column of a zone a comma skips the next zone. Is it so on the
Printer, which has shared the form's layout since #989?

**The probe.** One Sub Main program, built both ways, in session 0. Microsoft Print to PDF wrote to a local file, `ScaleMode` was 3, and the document ended with
`KillDoc`. Arial 8.28: a column of 30 pixels, so a zone of 420 and a tab stop of 240. Each row sets `CurrentX`, prints an "x" after the separator, and
says where that "x" began. The two builds said the same.

| From `CurrentX` | `Print , "x"` | `Spc(0)`; `Spc(1)` | a tab character |
|---|---|---|---|
| 0; -1; -37 | 420 | 0; 30 | 240 |
| 1 | 420 | **30**; 60 | 240 |
| 37 | 420 | 60; 90 | 240 |
| 389; 390 | 420 | 390; 420 | 480 |
| 391; 400; 419 | **840** | 420; 450 | 480 |
| 420 | 840 | 420; 450 | 480 |
| 421 | 840 | 450; 480 | 480 |
| 810 | 840 | 810; 840 | 960 |
| 811; 839 | **1260** | 840; 870 | 960 |
| -600 | 420 | 0; 30 | -240 |

**It's the [form's rule](print-on-a-form-zones-columns-currentx-and-textwidth.md) in every row:** whole columns, a started one as one, none short of 0, and tab stops
by pixels, rounded towards 0. HexIDE has one layout for both.
