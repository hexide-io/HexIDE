## The constants of VB6's own `.ocx` controls (2026-12-25, `/make`, native and p-code, SP6)

**The probe.** One form for each `.ocx`, without `Option Explicit`, reads every name I expected and logs its type and value: 443 names. A name VB6 doesn't have reads Empty there. VB6 SP6 `/make`, run on the Win10 guest on 2026-12-25 (hexide-vb6). Native code and p-code agree.

**A project that has the `.ocx` among its components knows its constants, all of them Longs.** 401 of the names exist:

| File | Controls | Constants found | HexIDE at `6b3fbd8ec` has |
|---|---|---|---|
| MSFLXGRD.OCX | MSFlexGrid | 77 | **none** |
| RICHTX32.OCX | RichTextBox | 31 | **none** |
| MSCOMCT2.OCX | DTPicker, MonthView, UpDown, FlatScrollBar | 37 | **7** |
| TABCTL32.OCX | SSTab | 12 | **6** |
| MSCOMCTL.OCX | ListView, TreeView, Toolbar and the rest | 132 | all |
| MSMASK32.OCX | MaskEdBox | 14 | all |
| COMDLG32.OCX | CommonDialog | 98 | all |

Every value HexIDE has is right.

**MSFLXGRD.OCX**

- `flexAlignLeftTop` 0, `flexAlignLeftCenter` 1, `flexAlignLeftBottom` 2, `flexAlignCenterTop` 3, `flexAlignCenterCenter` 4, `flexAlignCenterBottom` 5, `flexAlignRightTop` 6, `flexAlignRightCenter` 7, `flexAlignRightBottom` 8, `flexAlignGeneral` 9
- `flexSortNone` 0, `flexSortGenericAscending` 1, `flexSortGenericDescending` 2, `flexSortNumericAscending` 3, `flexSortNumericDescending` 4, `flexSortStringNoCaseAscending` 5, `flexSortStringNoCaseDescending` 6, `flexSortStringAscending` 7, `flexSortStringDescending` 8
- `flexFillSingle` 0, `flexFillRepeat` 1
- `flexFocusNone` 0, `flexFocusLight` 1, `flexFocusHeavy` 2
- `flexHighlightNever` 0, `flexHighlightAlways` 1, `flexHighlightWithFocus` 2
- `flexGridNone` 0, `flexGridFlat` 1, `flexGridInset` 2, `flexGridRaised` 3
- `flexMergeNever` 0, `flexMergeFree` 1, `flexMergeRestrictRows` 2, `flexMergeRestrictColumns` 3, `flexMergeRestrictAll` 4
- `flexSelectionFree` 0, `flexSelectionByRow` 1, `flexSelectionByColumn` 2
- `flexResizeNone` 0, `flexResizeColumns` 1, `flexResizeRows` 2, `flexResizeBoth` 3
- `flexTextFlat` 0, `flexTextRaised` 1, `flexTextInset` 2, `flexTextRaisedLight` 3, `flexTextInsetLight` 4
- `flexScrollBarNone` 0, `flexScrollBarHorizontal` 1, `flexScrollBarVertical` 2, `flexScrollBarBoth` 3
- `flexPictureColor` 0, `flexPictureMonochrome` 1
- `flexOLEDropNone` 0, `flexOLEDropManual` 1
- `flexFlat` 0, `flex3D` 1
- `flexBorderNone` 0, `flexBorderSingle` 1
- `flexDefault` 0, `flexArrow` 1, `flexCross` 2, `flexIBeam` 3, `flexIcon` 4
- `flexSize` 5, `flexSizeNESW` 6, `flexSizeNS` 7, `flexSizeNWSE` 8, `flexSizeEW` 9
- `flexUpArrow` 10, `flexHourglass` 11, `flexNoDrop` 12
- `flexArrowHourGlass` 13, `flexArrowQuestion` 14
- `flexSizeAll` 15, `flexCustom` 99

**RICHTX32.OCX**

- `rtfRTF` 0, `rtfText` 1, `rtfLeft` 0, `rtfRight` 1, `rtfCenter` 2, `rtfNone` 0, `rtfHorizontal` 1, `rtfVertical` 2, `rtfBoth` 3, `rtfWholeWord` 2, `rtfMatchCase` 4, `rtfNoHighlight` 8, `rtfFlat` 0, `rtfThreeD` 1, `rtfNoBorder` 0, `rtfFixedSingle` 1, `rtfCFText` 1
- `rtfCFRTF` -16639, `rtfCFBitmap` 2, `rtfCFFiles` 15
- `rtfDefault` 0, `rtfArrow` 1, `rtfIBeam` 3, `rtfHourglass` 11, `rtfCustom` 99
- `rtfOLEDropNone` 0, `rtfOLEDropManual` 1, `rtfOLEDropAutomatic` 2
- `rtfDisplayContent` 0, `rtfDisplayIcon` 1
- `rtfOutOfMemory` 7

**MSCOMCT2.OCX**

- `dtpLongDate` 0, `dtpShortDate` 1, `dtpTime` 2, `dtpCustom` 3, `mvwSunday` 1, `mvwMonday` 2, `mvwTuesday` 3, `mvwWednesday` 4, `mvwThursday` 5, `mvwFriday` 6, `mvwSaturday` 7
- `mvwCalendarBack` 0, `mvwCalendarDateNext` 2, `mvwCalendarDatePrev` 3
- `mvwCalendarDate` 1, `mvwCalendarDay` 4, `mvwCalendarWeekNum` 5
- `mvwNoWhere` 6
- `mvwTitleBack` 7, `mvwTitleBtnNext` 8, `mvwTitleBtnPrev` 9, `mvwTitleMonth` 10, `mvwTitleYear` 11
- `mvwTodayLink` 12, `cc2OrientationHorizontal` 1, `cc2OrientationVertical` 0
- `cc2AlignmentLeft` 0, `cc2AlignmentRight` 1
- `cc2None` 0, `cc2FixedSingle` 1
- `cc2Flat` 0, `cc23D` 1
- `cc2Both` 0, `cc2LeftUp` 1, `cc2RightDown` 2
- `fsb3D` 0, `fsbFlat` 1

**TABCTL32.OCX**

- `ssStyleTabbedDialog` 0, `ssStylePropertyPage` 1
- `ssTabOrientationTop` 0, `ssTabOrientationBottom` 1, `ssTabOrientationLeft` 2, `ssTabOrientationRight` 3
- `ssDefault` 0, `ssArrow` 1, `ssHourglass` 11, `ssCustom` 99
- `ssOLEDropNone` 0, `ssOLEDropManual` 1

- **Names that don't exist,** though they look as if they should: `flexSortCustom`, `flexScrollBoth` (it's `flexScrollBarBoth`), `cdlPDNoPageNumbers` (`cdlPDNoPageNums`), `msk3D` (`mskThreeD`), `lvwWholeWord` (`lvwWhole`).
- **`ImgCboDropdownCombo`** stops the compiler: "Function or interface marked as restricted, or the function uses an Automation type not supported in Visual Basic".

(scope: names I knew; a library may have more)
