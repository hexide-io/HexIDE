## The order of the lines in a `.frm`, and the case of a form's name (2026-12-27, VB6's IDE, SP6)

**The question.** Somebody, or another program, wrote a form's lines in an order of their own. What does VB6 make of them when it saves the form?

**The probe.** One form with 19 intrinsic controls and one with 17 OCX controls. An add-in in VB6's IDE set each property to another value, as far as the property took one, and saved the forms. Then **the lines within every block were turned upside down** (482 of 553 and 568 of 664 lines stood elsewhere), the form was opened, its `Caption` changed, and it was saved again. The same was done with the forms as VB6 had written them.

**VB6 puts every line in one fixed order.** Both saves of the first form were the same to the byte. The second one's differed in two lines, a DTPicker's `Format` and a MonthView's `StartOfWeek`, whose upper halves are random and change with every save.

- **The form and all intrinsic controls: alphabetically,** without regard to case. `Visible` stands before `WhatsThisHelpID` and `Width`.
- **An OCX control: first the Extender's lines alphabetically,** from `Align` to `Width`, **then its own in the order the OCX hands them over,** from `_ExtentX` on. So `Enabled`, `MousePointer` and `MouseIcon`, which belong to the OCX, stand among the later ones. The `MouseIcon` of an MSFlexGrid went to the same place from the top of the block and from its end.

| Control | Its own lines, after the Extender's |
|---|---|
| FlatScrollBar | `_ExtentX _ExtentY _Version MousePointer Enabled MouseIcon Appearance Arrows LargeChange Min Max Orientation SmallChange Value` |
| MonthView | `_ExtentX _ExtentY _Version BorderStyle Appearance MousePointer Enabled MouseIcon OLEDropMode MonthColumns MonthRows MultiSelect ScrollRate ShowToday ShowWeekNumbers StartOfWeek CurrentDate` |
| DTPicker | `_ExtentX _ExtentY _Version MousePointer Enabled MouseIcon OLEDropMode CheckBox CustomFormat Format UpDown CurrentDate` |
| RichTextBox | `_ExtentX _ExtentY _Version BorderStyle Enabled HideSelection MultiLine ReadOnly ScrollBars MousePointer DisableNoScroll MaxLength BulletIndent Appearance RightMargin AutoVerbMenu OLEDragMode OLEDropMode TextRTF MouseIcon` |
| ImageCombo | `_ExtentX _ExtentY _Version ForeColor BackColor MousePointer Enabled MouseIcon OLEDragMode OLEDropMode Indentation Locked Text` |
| TabStrip | `_ExtentX _ExtentY TabWidthStyle MultiRow ShowTips TabFixedWidth TabFixedHeight HotTracking MultiSelect Placement Separators TabMinWidth TabStyle _Version Tabs MousePointer Enabled MouseIcon OLEDropMode` |
| Toolbar | `_ExtentX _ExtentY ButtonWidth ButtonHeight ToolTips AllowCustomize Wrappable HelpContextID HelpFile Style TextAlignment _Version BorderStyle MousePointer Enabled MouseIcon OLEDropMode` |
| ListView | `_ExtentX _ExtentY View Arrange LabelEdit SortOrder Sorted MultiSelect LabelWrap HideSelection HideColumnHeaders OLEDragMode OLEDropMode AllowReorder Checkboxes FlatScrollBar FullRowSelect GridLines HotTracking HoverSelection PictureAlignment TextBackground _Version ForeColor BackColor Appearance MousePointer Enabled MouseIcon OLEDragMode OLEDropMode NumItems Picture` |
| TreeView | `_ExtentX _ExtentY _Version HideSelection Indentation LabelEdit LineStyle PathSeparator Sorted Style Checkboxes FullRowSelect HotTracking Scroll SingleSel BorderStyle Appearance MousePointer Enabled MouseIcon OLEDragMode OLEDropMode` |
| ProgressBar | `_ExtentX _ExtentY _Version BorderStyle Appearance MousePointer Enabled MouseIcon OLEDropMode Min Max Orientation Scrolling` |
| Slider | `_ExtentX _ExtentY _Version BorderStyle MousePointer Enabled MouseIcon OLEDropMode Orientation LargeChange SmallChange Min Max SelectRange SelStart SelLength TickStyle TickFrequency Value TextPosition` |
| SSTab | `_ExtentX _ExtentY _Version TabOrientation Style MousePointer Tab TabHeight TabMaxWidth WordWrap ShowFocusRect Enabled OLEDropMode MouseIcon TabCaption(0)` and the other tabs' lines |
| MSFlexGrid | `_ExtentX _ExtentY _Version RowHeightMin WordWrap Redraw AllowBigSelection ScrollTrack Enabled TextStyle TextStyleFixed FocusRect HighLight FillStyle GridLines GridLinesFixed ScrollBars SelectionMode MergeCells AllowUserResizing PictureType BorderStyle Appearance MousePointer GridLineWidth FormatString MouseIcon OLEDropMode` |
| StatusBar | `_ExtentX _ExtentY Style SimpleText ShowTips _Version Panels MousePointer Enabled MouseIcon OLEDropMode` |
| CommonDialog | `_ExtentX _ExtentY _Version CancelError Copies DefaultExt DialogTitle FileName Filter FilterIndex Flags FontBold FontItalic FontSize FontStrikeThru FontUnderLine FromPage HelpCommand HelpContext HelpFile HelpKey InitDir Max Min MaxFileSize PrinterDefault ToPage Orientation` |
| MaskEdBox | `_ExtentX _ExtentY _Version BorderStyle ClipMode MousePointer Appearance PromptInclude AllowPrompt AutoTab HideSelection Enabled MaxLength OLEDragMode OLEDropMode MouseIcon Format Mask PromptChar OLEDragMode OLEDropMode` |
| UpDown | `_ExtentX _ExtentY _Version Value Acceleration Alignment BuddyControl BuddyDispid OrigLeft OrigTop OrigRight OrigBottom Increment Max Min Orientation SyncBuddy Wrap BuddyProperty Enabled OLEDropMode` |

The table has the lines that were written. A property with its default value has none, and `Font` wasn't changed here.

### The case of the form's name

A form whose two names differ in case, opened, its `Caption` changed, saved:

| `Begin VB.Form` | `Attribute VB_Name` | Saved | `form1.Tag = FORM1.Caption` in its code |
|---|---|---|---|
| `form1` | `"Form1"` | both as they were | `Form1.Tag = Form1.Caption` |
| `Form1` | `"form1"` | both as they were | `form1.Tag = form1.Caption` |
| `FORM1` | `"Form1"` | both as they were | `Form1.Tag = Form1.Caption` |
| `Other` | `"Form1"` | **`Other` in both** | |

**VB6 leaves the case of both lines alone, and writes the code after the attribute.** Only where they're two names does the `Begin` line win. A control `command1` with a `Command1_Click` kept both as well.

### Menus, control arrays, a `Font` group, an MDI form, a UserControl

Five more files, written by hand, saved by the IDE, turned upside down (26 of 54 lines, 54 of 84, 72 of 91, 24 of 38, 36 of 56) and saved again. **Each came out the same to the byte** as the one that wasn't turned.

- **A menu's lines, an MDI form's and a UserControl's: alphabetically,** as a form's. So are a control array's, with `Index` at its place in the alphabet.
- **The menus stay in the order they had in the file,** also an array whose numbers run 2, 0, 1.
- **Within a `Font` group the order isn't alphabetical:** `Name`, `Size`, `Charset`, `Weight`, `Underline`, `Italic`, `Strikethrough`. The group itself stands where `Font` belongs in the alphabet, before `ForeColor` and `Height`. In a ListView it stands behind `Appearance`, among the OCX's own lines.
- **The controls keep their order, and Labels move to the end.** A Label written as the second of six controls was written as the last one, behind everything that has a window. So was one before a TextBox and a ListView. Neither `TabIndex` nor `Index` nor the name counts.

**Not measured:** an Image, a Shape and a Line in that place, two Labels between other controls, and a UserControl with a picture for its toolbox.
