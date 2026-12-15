# VB6's `Printer` object at run time, writing each document as a PDF first

Design-record issue: [#7107](https://github.com/hexide-io/HexIDE/issues/7107). The maintainer accepted a PDF-first step,
as the supervisor relayed on 2026-12-14. Each document a program prints becomes a PDF file. Real printers come later,
through #45's platform paths.

## Why

A program that touches `Printer` or `Printers` stops the run: both names are refused, untrappably
(`IDE/HexIDE.Runtime/Interpreter/VbIntrinsicNames.cs:63-69`, #871). On 2026-12-14 hexide-res counted, over its corpus,
576 projects that use `Printer`:
- 389 call `EndDoc`;
- 237 call `CommonDialog.ShowPrinter`;
- 190 read `Printer.hDC`;
- 140 use `Printers`;
- 88 `Set Printer =`;
- 67 call `PrintForm`.

"Printing" is on the release notes' Still-missing line.

## What Changes

Everything below is **Proposed** for review. This change records a design and implements nothing.

- **`Printer` and `Printers` exist at run time.** `Printers` holds one printer, the PDF device, and `Printer` is that
  printer. Its page metrics and defaults are the ones the oracle measures for Microsoft Print to PDF. Its name is
  HexIDE's own and names no product.
- **`EndDoc` writes a new PDF** in a printed-documents folder. The default is a `Printouts` folder in the user's
  documents. A file is never overwritten. `KillDoc` writes nothing.
- **The person is told** where each document went, by a notice that never takes activation from the program's windows.
  In F5 the IDE shows it. A made program shows its own.
- **One font rule.** A face reaches the PDF only if `HexIDE.Pdf`'s embedding rule passes it. That is #45's rule, which
  the supervisor's review of #45 moves into an assembly the IDE and the runtime both reference. The program measures the
  face it asked for, and the notice names any face substituted.
- **One text engine.** `Print`'s layout, `TextWidth` and `TextHeight` are written once, for a form, a PictureBox and the
  Printer alike, with #989.
- **One drawing state.** `Line`, `Circle` and `PSet` share #988's pen, fill and coordinate rules. The page draws them as
  vectors.
- **`hDC` stays refused,** naming #6383, until `Declare` calls run and a real printer supplies a device context.

## Capabilities

### New Capabilities

- `printer-object`: the run-time `Printer` and `Printers`, the PDF device, where a document goes, how the person learns
  of it, and which faces it may embed.

### Modified Capabilities

None. #45's `printing` capability isn't archived yet. This change uses the rule from it, by reference, and doesn't
alter it.

## Impact

- `HexIDE.Runtime` gains a `Printing/` folder.
- `HexIDE.Runtime` references `HexIDE.Pdf`, which the review of #45 creates.
- `IProgramHost` gains two operations: the printed-documents folder, and a document printed.
- #7000's run request gains the folder, and its runner gains a `hexide/documentPrinted` event.
- The IDE's Options gain the folder, and the IDE gains the notice, with new localized keys.
- No VB6 file format changes, and the language server is untouched.

## Settled at review

The supervisor reviewed this design on 2026-12-14 and settled its three questions:
1. **A folder, not a prompt at `EndDoc`** (decision 2). A VB6 program prints with no dialog, and a modal prompt would
   change its focus and the order of its events. A setting to prompt can come later if anyone asks for one.
2. **`PDF` as the device's name** (decision 1): neutral, safe for a white-labelled build, and fixed ASCII.
3. **A made program shows a notice** (decision 3), once per `EndDoc` and without taking activation. Output written
   silently into a folder the person doesn't know about is worse than the divergence, which is recorded.

## Considered and rejected

- **Listing the host's real printers while writing PDFs.** A program choosing "HP LaserJet" would get a PDF under that
  printer's name. That's a wrong value, since the program reads a device that isn't the one in use.
- **Naming the device as Microsoft Print to PDF.** Programs keyed to that name would assume its behaviour, such as its
  save prompt, and the name belongs to another product.
- **Drawing the Printer on #988's pixel buffer.** That buffer is screen pixels tied to a control. A page needs the
  printer's resolution, and a PDF keeps vectors.
- **A second embedding rule in the runtime.** That's two answers to one licence question. `HexIDE.Pdf` holds the only
  one.
