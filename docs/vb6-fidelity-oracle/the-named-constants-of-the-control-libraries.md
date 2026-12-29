## The named constants of the control libraries, all 896 of them (2026-12-26, #9017, `/make`, native, SP6)

**The question.** Which named constants of the eight in-box control libraries can a program use, by which spellings, and what wins when a name is there twice?

**The probe.**
- **The type libraries,** read with `scripts/dump-typelib-constants.ps1`: MSCOMCTL, MSFLXGRD, RICHTX32, COMDLG32, TABCTL32, MSCOMCT2, MSMASK32 and COMCTL32. The result is in `corpus/inbox-controls/typelib/`.
- **A program that prints every one** in three spellings, with a line of its own for each. VB6 was given the program again without each line it refused, until it built. The first seven libraries were in one project, COMCTL32 in another.
- **55 programs with one statement each,** for the names of enums that more than one library has, with the seven libraries in one order and then in the other.

**The answer.**

| | |
|---|---|
| Usable | 893 of 896, each as `flexSortNone`, `MSFlexGridLib.flexSortNone` and `MSFlexGridLib.SortSettings.flexSortNone` |
| Type | a Long, all of them |
| Refused | `ImgCboDropdownCombo`, `ImgCboSimpleCombo` and `ImgCboDropdownList`, in all three spellings: "Function or interface marked as restricted, or the function uses an Automation type not supported in Visual Basic" |
| The same name in two of the seven | none |

**A program's own name wins:** a local variable, and a `Public Const` or a `Function` of another module. `RichTextLib.rtfCenter` still gives the library's.

**An enum's name on its own means one enum only.** Eleven of the enums are in more than one library: `ErrorConstants` is in all seven.
- **VBRUN's comes first.** `OLEDropConstants.vbOLEDropManual` builds. `OLEDropConstants.flexOLEDropManual` doesn't, in either order.
- **Then the first library's in the project file.** With MSCOMCT2 before MSMASK32, `FormatConstants.dtpLongDate` builds and `FormatConstants.mskDefaultFormat` doesn't. In the other order it's the other way round.
- **VB6 looks no further:** the error is "Method or data member not found".

So `ErrorConstants.cdlCancel` depends on the order of the references, and `cdlCancel` alone never does.

**HexIDE** gives the same, but it takes the three restricted ones as well.
