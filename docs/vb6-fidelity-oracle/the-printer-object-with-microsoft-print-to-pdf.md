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
