## Every name on every intrinsic control, through CallByName (2026-12-22, #7569, `/make`, native and p-code, SP6)

**The question.** [CallByName](callbyname.md) has rows for the common members. What does VB6 answer for the rest: every name on
each control's own list in the type library, with each call type, and with too many arguments or the wrong kind? (hexide-docs,
sitting 9. The names are the 832 that `VB6.OLB` lists for 19 intrinsic controls, hidden ones included. The Data control isn't
here: the probe program stopped at it. Native and p-code agreed, on the 13,602 rows p-code finished and on four controls run
again.)

### The rule these rows support

1. **A name the control's own list leaves out is 438,** for every call type. So is a call type other than 1, 2, 3, 4 and 8.
2. **VbLet and VbSet with no value are 446,** and that comes before the name: `CallByName(Label1, "Nope", VbLet)` is 446.
3. **Then it goes by what the list says the member is.**
   - **A plain value** (rows 1, 3, 4 and 6 below): a Method call and a Set are 438, an argument is 385, and a form as its value 13.
   - **A property with no Let** is 383 where only a running program has it (`hWnd`, `hDC`, `ListCount`, `NewIndex`, `SelCount`,
     `List`) and 382 where only the designer sets it.
   - **An indexed one** without its index is 385, and with one too many 450.
   - **A picture:** 13 for a value that isn't an object, and 481 for a form.
   - **A method:** 438 for Get, Let and Set, and 450 for the wrong number of arguments.
4. **Reached as the control's default,** with `""` or `_Default`, a surplus argument is 344 and not 385.
5. **Call type 3 is a method call and a read at once:** for a method it gave what 1 gives, and for a property what 2 gives.

**The names that don't fit:** a Timer answers `Left` and `Top`, which its list leaves out: 393 for Get, 382 for Let, and 385 for a Get with an argument. A Shape and
a Line list `Drag` and take it. Fifteen controls list `AddItem`, `RemoveItem` and `Clear`, which they don't have: the number of
arguments is checked first, 450, and then it's 438. `RemoveItem "x"` is 13 there.

### The table

The heads are the call type and the arguments after it: `4, 1` is `CallByName ctl, name, VbLet, 1`. **ok** is no error and nothing
returned, and **value** is a value of the property's type.

| # | Names | `1` | `1, 1` | `1, 1, 1` | `1`, five `1`s | `2` | `2, 1` | `2, 1, 1` | `4, 1` | `4, 1, 1` | `4, Form1` | `8, 1` | `8, 1, 1` | `8, Form1` |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | 472 | 438 | 438 | 438 | 438 | value | 385 | 385 | ok | 385 | 13 | 438 | 438 | 438 |
| 2 | 41 | 438 | 438 | 438 | 438 | value | 385 | 385 | 13 | 385 | 481 | 13 | 385 | 481 |
| 3 | 35 | 438 | 438 | 438 | 438 | value | 385 | 385 | 382 | 385 | 13 | 438 | 438 | 438 |
| 4 | 24 | 438 | 438 | 438 | 438 | value | 385 | 385 | 383 | 385 | 13 | 438 | 438 | 438 |
| 5 | 20 | ok | 450 | 450 | 450 | 438 | 438 | 438 | 438 | 438 | 438 | 438 | 438 | 438 |
| 6 | 19 | 438 | 438 | 438 | 438 | 343 | 385 | 385 | 382 | 385 | 13 | 438 | 438 | 438 |
| 7 | 19 | 438 | 438 | 438 | 438 | 450 | value | 344 | 438 | ok | 13 | 13 | 385 | 383 |
| 8 | 17 | 438 | 438 | 438 | 438 | 450 | value | 344 | 438 | ok | 13 | 13 | 385 | ok |
| 9 | 17 | 438 | 438 | 438 | 438 | value | 385 | 385 | 380 | 385 | 13 | 438 | 438 | 438 |
| 10 | 17 | ok | ok | 450 | 450 | 438 | 438 | 438 | 438 | 438 | 438 | 438 | 438 | 438 |
| 11 | 16 | 450 | ok | ok | 450 | 438 | 438 | 438 | 438 | 438 | 438 | 438 | 438 | 438 |
| 12 | 15 | 438 | 450 | 450 | 450 | 438 | 438 | 438 | 438 | 438 | 438 | 438 | 438 | 438 |
| 13 | 15 | 450 | 438 | 438 | 450 | 438 | 438 | 438 | 438 | 438 | 438 | 438 | 438 | 438 |
| 14 | 15 | 450 | 438 | 450 | 450 | 438 | 438 | 438 | 438 | 438 | 438 | 438 | 438 | 438 |
| 15 | 14 | 438 | 438 | 438 | 438 | value | 344 | 344 | ok | 344 | 13 | 438 | 438 | 438 |
| 16 | 12 | 438 | 438 | 438 | 438 | value | value | value | ok | 450 | 13 | 13 | 385 | 13 |
| 17 | 12 | 5 | 450 | 450 | 450 | 438 | 438 | 438 | 438 | 438 | 438 | 438 | 438 | 438 |
| 18 | 7 | 438 | 438 | 438 | 438 | 438 | 438 | 438 | 438 | 438 | 438 | 13 | 385 | 425 |
| 19 | 7 | 438 | 438 | 438 | 438 | 91 | 91 | 91 | 91 | 91 | 91 | 13 | 385 | 7 |
| 20 | 3 | 438 | 438 | 438 | 438 | 385 | 381 | 450 | 385 | 381 | 385 | 438 | 438 | 438 |
| 21 | 3 | 438 | 438 | 438 | 438 | 385 | value | 450 | 385 | 383 | 385 | 438 | 438 | 438 |
| 22 | 3 | 450 | 450 | 450 | 450 | 438 | 438 | 438 | 438 | 438 | 438 | 438 | 438 | 438 |
| 23 | 2 | 438 | 438 | 438 | 438 | 385 | value | 450 | 385 | 381 | 385 | 438 | 438 | 438 |
| 24 | 2 | 438 | 438 | 438 | 438 | value | 344 | 344 | 13 | 344 | 481 | 13 | 344 | 481 |
| 25 | 2 | 438 | 438 | 438 | 438 | value | 385 | 385 | 381 | 385 | 13 | 438 | 438 | 438 |
| 26 | 2 | 438 | 438 | 438 | 438 | value | 385 | 385 | 7 | 385 | 13 | 438 | 438 | 438 |
| 27 | 2 | 438 | 438 | 438 | 438 | value | 385 | 385 | 76 | 385 | 13 | 438 | 438 | 438 |
| 28 | 2 | 450 | 5 | 450 | 450 | 438 | 438 | 438 | 438 | 438 | 438 | 438 | 438 | 438 |
| 29 | 2 | 450 | ok | 5 | 450 | 438 | 438 | 438 | 438 | 438 | 438 | 438 | 438 | 438 |
| 30 | 2 | 450 | value | 450 | 450 | 438 | 438 | 438 | 438 | 438 | 438 | 438 | 438 | 438 |
| 31 | 2 | 450 | value | value | 450 | 438 | 438 | 438 | 438 | 438 | 438 | 438 | 438 | 438 |
| 32 | 1 | 438 | 438 | 438 | 438 | 385 | value | 450 | 385 | ok | 385 | 438 | 438 | 438 |
| 33 | 1 | 438 | 438 | 438 | 438 | value | 344 | 344 | 53 | 344 | 13 | 438 | 438 | 438 |
| 34 | 1 | 438 | 438 | 438 | 438 | value | 344 | 344 | 68 | 344 | 13 | 438 | 438 | 438 |
| 35 | 1 | 438 | 438 | 438 | 438 | value | 344 | 344 | 76 | 344 | 13 | 438 | 438 | 438 |
| 36 | 1 | 438 | 438 | 438 | 438 | value | 385 | 385 | 13 | 385 | 383 | 13 | 385 | 383 |
| 37 | 1 | 438 | 438 | 438 | 438 | value | 385 | 385 | 387 | 385 | 13 | 438 | 438 | 438 |
| 38 | 1 | 438 | 438 | 438 | 438 | value | 385 | 385 | 53 | 385 | 13 | 438 | 438 | 438 |
| 39 | 1 | 438 | 438 | 438 | 438 | value | 385 | 385 | 68 | 385 | 13 | 438 | 438 | 438 |
| 40 | 1 | 450 | 450 | 450 | 13 | 438 | 438 | 438 | 438 | 438 | 438 | 438 | 438 | 438 |
| 41 | 1 | 450 | 450 | value | 450 | 438 | 438 | 438 | 438 | 438 | 438 | 438 | 438 | 438 |
| 42 | 1 | 450 | ok | ok | ok | 438 | 438 | 438 | 438 | 438 | 438 | 438 | 438 | 438 |

**In rows 7, 8 and 16, a Get with one argument indexes the object:** `CallByName(Text1, "Parent", 2, 1)` is the form's second control,
read as a String. A plain `v = CallByName(Text1, "Parent", 2)` is 450 only because `v =` asks the form for its default: with
`Set` it works.

**Which names are in which row:**

- **CheckBox:** **1** `Alignment`, `Appearance`, `BackColor`, `Caption`, `CausesValidation`, `DataChanged`, `DataField`, `DataMember`, `DragMode`, `Enabled`, `FontBold`, `FontItalic`, `FontSize`, `FontStrikethru`, `FontUnderline`, `ForeColor`, `Height`, `HelpContextID`, `Left`, `MaskColor`, `MousePointer`, `OLEDropMode`, `RightToLeft`, `TabIndex`, `TabStop`, `Tag`, `ToolTipText`, `Top`, `UseMaskColor`, `Value`, `Visible`, `WhatsThisHelpID`, `Width`; **2** `DisabledPicture`, `DownPicture`, `DragIcon`, `MouseIcon`, `Picture`; **3** `Name`, `Style`; **4** `hWnd`; **5** `Refresh`; **6** `Index`; **7** `Parent`; **8** `Container`; **9** `FontName`; **10** `ZOrder`; **11** `Move`; **12** `Clear`; **13** `AddItem`; **14** `RemoveItem`; **15** `_Default`; **16** `Font`; **17** `SetFocus`; **18** `DataFormat`; **19** `DataSource`.
- **ComboBox:** **1** `Appearance`, `BackColor`, `CausesValidation`, `DataChanged`, `DataField`, `DataMember`, `DragMode`, `Enabled`, `FontBold`, `FontItalic`, `FontSize`, `FontStrikethru`, `FontUnderline`, `ForeColor`, `HelpContextID`, `Left`, `Locked`, `MousePointer`, `OLEDragMode`, `OLEDropMode`, `RightToLeft`, `SelLength`, `SelStart`, `SelText`, `TabIndex`, `TabStop`, `Tag`, `Text`, `ToolTipText`, `Top`, `Visible`, `WhatsThisHelpID`, `Width`; **2** `DragIcon`, `MouseIcon`; **3** `IntegralHeight`, `Name`, `Sorted`, `Style`; **4** `Height`, `ListCount`, `NewIndex`, `hWnd`; **5** `Clear`, `Refresh`; **6** `Index`; **7** `Parent`; **8** `Container`; **9** `FontName`, `ListIndex`, `TopIndex`; **10** `ZOrder`; **11** `Move`; **15** `_Default`; **16** `Font`; **17** `SetFocus`; **18** `DataFormat`; **19** `DataSource`; **20** `ItemData`; **23** `List`; **28** `RemoveItem`; **29** `AddItem`.
- **CommandButton:** **1** `Appearance`, `BackColor`, `Cancel`, `Caption`, `CausesValidation`, `Default`, `DragMode`, `Enabled`, `FontBold`, `FontItalic`, `FontSize`, `FontStrikethru`, `FontUnderline`, `Height`, `HelpContextID`, `Left`, `MaskColor`, `MousePointer`, `OLEDropMode`, `RightToLeft`, `TabIndex`, `TabStop`, `Tag`, `ToolTipText`, `Top`, `UseMaskColor`, `Value`, `Visible`, `WhatsThisHelpID`, `Width`; **2** `DisabledPicture`, `DownPicture`, `DragIcon`, `MouseIcon`, `Picture`; **3** `Name`, `Style`; **4** `hWnd`; **5** `Refresh`; **6** `Index`; **7** `Parent`; **8** `Container`; **9** `FontName`; **10** `ZOrder`; **11** `Move`; **12** `Clear`; **13** `AddItem`; **14** `RemoveItem`; **15** `_Default`; **16** `Font`; **17** `SetFocus`.
- **DirListBox:** **1** `Appearance`, `BackColor`, `CausesValidation`, `DragMode`, `Enabled`, `FontBold`, `FontItalic`, `FontSize`, `FontStrikethru`, `FontUnderline`, `ForeColor`, `Height`, `HelpContextID`, `Left`, `MousePointer`, `OLEDragMode`, `OLEDropMode`, `TabIndex`, `TabStop`, `Tag`, `ToolTipText`, `Top`, `TopIndex`, `Visible`, `WhatsThisHelpID`, `Width`; **2** `DragIcon`, `MouseIcon`; **3** `Name`; **4** `ListCount`, `hWnd`; **5** `Refresh`; **6** `Index`; **7** `Parent`; **8** `Container`; **9** `FontName`; **10** `ZOrder`; **11** `Move`; **12** `Clear`; **13** `AddItem`; **14** `RemoveItem`; **16** `Font`; **17** `SetFocus`; **21** `List`; **25** `ListIndex`; **27** `Path`; **35** `_Default`.
- **DriveListBox:** **1** `Appearance`, `BackColor`, `CausesValidation`, `DragMode`, `Enabled`, `FontBold`, `FontItalic`, `FontSize`, `FontStrikethru`, `FontUnderline`, `ForeColor`, `HelpContextID`, `Left`, `MousePointer`, `OLEDropMode`, `TabIndex`, `TabStop`, `Tag`, `ToolTipText`, `Top`, `TopIndex`, `Visible`, `WhatsThisHelpID`, `Width`; **2** `DragIcon`, `MouseIcon`; **3** `Name`; **4** `Height`, `ListCount`, `hWnd`; **5** `Refresh`; **6** `Index`; **7** `Parent`; **8** `Container`; **9** `FontName`; **10** `ZOrder`; **11** `Move`; **12** `Clear`; **13** `AddItem`; **14** `RemoveItem`; **16** `Font`; **17** `SetFocus`; **21** `List`; **25** `ListIndex`; **34** `_Default`; **39** `Drive`.
- **FileListBox:** **1** `Appearance`, `Archive`, `BackColor`, `CausesValidation`, `DragMode`, `Enabled`, `FontBold`, `FontItalic`, `FontSize`, `FontStrikethru`, `FontUnderline`, `ForeColor`, `Height`, `HelpContextID`, `Hidden`, `Left`, `ListIndex`, `MousePointer`, `Normal`, `OLEDragMode`, `OLEDropMode`, `Pattern`, `ReadOnly`, `System`, `TabIndex`, `TabStop`, `Tag`, `ToolTipText`, `Top`, `TopIndex`, `Visible`, `WhatsThisHelpID`, `Width`; **2** `DragIcon`, `MouseIcon`; **3** `MultiSelect`, `Name`; **4** `ListCount`, `hWnd`; **5** `Refresh`; **6** `Index`; **7** `Parent`; **8** `Container`; **9** `FontName`; **10** `ZOrder`; **11** `Move`; **12** `Clear`; **13** `AddItem`; **14** `RemoveItem`; **16** `Font`; **17** `SetFocus`; **21** `List`; **27** `Path`; **32** `Selected`; **33** `_Default`; **38** `FileName`.
- **Frame:** **1** `Appearance`, `BackColor`, `BorderStyle`, `Caption`, `ClipControls`, `DragMode`, `Enabled`, `FontBold`, `FontItalic`, `FontSize`, `FontStrikethru`, `FontUnderline`, `ForeColor`, `Height`, `HelpContextID`, `Left`, `MousePointer`, `OLEDropMode`, `RightToLeft`, `TabIndex`, `Tag`, `ToolTipText`, `Top`, `Visible`, `WhatsThisHelpID`, `Width`; **2** `DragIcon`, `MouseIcon`; **3** `Name`; **4** `hWnd`; **5** `Refresh`; **6** `Index`; **7** `Parent`; **8** `Container`; **9** `FontName`; **10** `ZOrder`; **11** `Move`; **12** `Clear`; **13** `AddItem`; **14** `RemoveItem`; **15** `_Default`; **16** `Font`.
- **HScrollBar:** **1** `CausesValidation`, `DragMode`, `Enabled`, `Height`, `HelpContextID`, `LargeChange`, `Left`, `Max`, `Min`, `MousePointer`, `SmallChange`, `TabIndex`, `TabStop`, `Tag`, `Top`, `Value`, `Visible`, `WhatsThisHelpID`, `Width`; **2** `DragIcon`, `MouseIcon`; **3** `Name`; **4** `hWnd`; **5** `Refresh`; **6** `Index`; **7** `Parent`; **8** `Container`; **10** `ZOrder`; **11** `Move`; **12** `Clear`; **13** `AddItem`; **14** `RemoveItem`; **15** `_Default`; **17** `SetFocus`; **26** `RightToLeft`.
- **Image:** **1** `Appearance`, `BorderStyle`, `DataChanged`, `DataField`, `DataMember`, `DragMode`, `Enabled`, `Height`, `Left`, `MousePointer`, `OLEDragMode`, `OLEDropMode`, `Stretch`, `Tag`, `ToolTipText`, `Top`, `Visible`, `WhatsThisHelpID`, `Width`; **2** `DragIcon`, `MouseIcon`, `Picture`; **3** `Name`; **5** `Refresh`; **6** `Index`; **7** `Parent`; **8** `Container`; **10** `ZOrder`; **11** `Move`; **12** `Clear`; **13** `AddItem`; **14** `RemoveItem`; **18** `DataFormat`; **19** `DataSource`; **24** `_Default`.
- **Label:** **1** `Alignment`, `Appearance`, `AutoSize`, `BackColor`, `BackStyle`, `BorderStyle`, `Caption`, `DataChanged`, `DataField`, `DataMember`, `DragMode`, `Enabled`, `FontBold`, `FontItalic`, `FontSize`, `FontStrikethru`, `FontUnderline`, `ForeColor`, `Height`, `Left`, `MousePointer`, `OLEDropMode`, `RightToLeft`, `TabIndex`, `Tag`, `ToolTipText`, `Top`, `UseMnemonic`, `Visible`, `WhatsThisHelpID`, `Width`, `WordWrap`; **2** `DragIcon`, `MouseIcon`; **3** `Name`; **5** `Refresh`; **6** `Index`; **7** `Parent`; **8** `Container`; **9** `FontName`; **10** `ZOrder`; **11** `Move`; **12** `Clear`; **13** `AddItem`; **14** `RemoveItem`; **15** `_Default`; **16** `Font`; **18** `DataFormat`; **19** `DataSource`.
- **Line:** **1** `BorderColor`, `BorderStyle`, `BorderWidth`, `DrawMode`, `Tag`, `Visible`, `X1`, `X2`, `Y1`, `Y2`; **3** `Name`; **5** `Refresh`; **6** `Index`; **7** `Parent`; **8** `Container`; **10** `ZOrder`; **12** `Clear`; **13** `AddItem`; **14** `RemoveItem`; **15** `_Default`.
- **ListBox:** **1** `Appearance`, `BackColor`, `CausesValidation`, `DataChanged`, `DataField`, `DataMember`, `DragMode`, `Enabled`, `FontBold`, `FontItalic`, `FontSize`, `FontStrikethru`, `FontUnderline`, `ForeColor`, `Height`, `HelpContextID`, `Left`, `MousePointer`, `OLEDragMode`, `OLEDropMode`, `RightToLeft`, `TabIndex`, `TabStop`, `Tag`, `Text`, `ToolTipText`, `Top`, `Visible`, `WhatsThisHelpID`, `Width`; **2** `DragIcon`, `MouseIcon`; **3** `IntegralHeight`, `MultiSelect`, `Name`, `Sorted`, `Style`; **4** `ListCount`, `NewIndex`, `SelCount`, `hWnd`; **5** `Clear`, `Refresh`; **6** `Index`; **7** `Parent`; **8** `Container`; **9** `Columns`, `FontName`, `ListIndex`, `TopIndex`; **10** `ZOrder`; **11** `Move`; **15** `_Default`; **16** `Font`; **17** `SetFocus`; **18** `DataFormat`; **19** `DataSource`; **20** `ItemData`, `Selected`; **23** `List`; **28** `RemoveItem`; **29** `AddItem`.
- **Menu:** **1** `Caption`, `Enabled`, `HelpContextID`, `Tag`, `Visible`; **3** `Name`, `WindowList`; **6** `Index`; **7** `Parent`; **15** `_Default`; **37** `Checked`.
- **OptionButton:** **1** `Alignment`, `Appearance`, `BackColor`, `Caption`, `CausesValidation`, `DragMode`, `Enabled`, `FontBold`, `FontItalic`, `FontSize`, `FontStrikethru`, `FontUnderline`, `ForeColor`, `Height`, `HelpContextID`, `Left`, `MaskColor`, `MousePointer`, `OLEDropMode`, `RightToLeft`, `TabIndex`, `TabStop`, `Tag`, `ToolTipText`, `Top`, `UseMaskColor`, `Value`, `Visible`, `WhatsThisHelpID`, `Width`; **2** `DisabledPicture`, `DownPicture`, `DragIcon`, `MouseIcon`, `Picture`; **3** `Name`, `Style`; **4** `hWnd`; **5** `Refresh`; **6** `Index`; **7** `Parent`; **8** `Container`; **9** `FontName`; **10** `ZOrder`; **11** `Move`; **12** `Clear`; **13** `AddItem`; **14** `RemoveItem`; **15** `_Default`; **16** `Font`; **17** `SetFocus`.
- **PictureBox:** **1** `Align`, `Appearance`, `AutoRedraw`, `AutoSize`, `BackColor`, `BorderStyle`, `CausesValidation`, `ClipControls`, `CurrentX`, `CurrentY`, `DataChanged`, `DataField`, `DataMember`, `DragMode`, `DrawMode`, `DrawStyle`, `DrawWidth`, `Enabled`, `FillColor`, `FillStyle`, `FontBold`, `FontItalic`, `FontSize`, `FontStrikethru`, `FontTransparent`, `FontUnderline`, `ForeColor`, `Height`, `HelpContextID`, `Left`, `MousePointer`, `OLEDragMode`, `OLEDropMode`, `RightToLeft`, `ScaleHeight`, `ScaleLeft`, `ScaleMode`, `ScaleTop`, `ScaleWidth`, `TabIndex`, `TabStop`, `Tag`, `ToolTipText`, `Top`, `Visible`, `WhatsThisHelpID`, `Width`; **2** `DragIcon`, `MouseIcon`, `Picture`; **3** `HasDC`, `Name`; **4** `hDC`, `hWnd`; **5** `Cls`, `Refresh`; **6** `Index`; **7** `Parent`; **8** `Container`; **9** `FontName`; **10** `ZOrder`; **11** `Move`; **16** `Font`; **17** `SetFocus`; **18** `DataFormat`; **19** `DataSource`; **22** `Circle`, `Line`, `PSet`; **24** `_Default`; **30** `TextHeight`, `TextWidth`; **31** `ScaleX`, `ScaleY`; **36** `Image`; **40** `PaintPicture`; **41** `Point`; **42** `Scale`.
- **Shape:** **1** `BackColor`, `BackStyle`, `BorderColor`, `BorderStyle`, `BorderWidth`, `DrawMode`, `FillColor`, `FillStyle`, `Height`, `Left`, `Shape`, `Tag`, `Top`, `Visible`, `Width`; **3** `Name`; **5** `Refresh`; **6** `Index`; **7** `Parent`; **8** `Container`; **10** `ZOrder`; **11** `Move`; **12** `Clear`; **13** `AddItem`; **14** `RemoveItem`; **15** `_Default`.
- **TextBox:** **1** `Alignment`, `Appearance`, `BackColor`, `BorderStyle`, `CausesValidation`, `DataChanged`, `DataField`, `DataMember`, `DragMode`, `Enabled`, `FontBold`, `FontItalic`, `FontSize`, `FontStrikethru`, `FontUnderline`, `ForeColor`, `Height`, `HelpContextID`, `Left`, `Locked`, `MaxLength`, `MousePointer`, `OLEDragMode`, `OLEDropMode`, `PasswordChar`, `RightToLeft`, `SelLength`, `SelStart`, `SelText`, `TabIndex`, `TabStop`, `Tag`, `Text`, `ToolTipText`, `Top`, `Visible`, `WhatsThisHelpID`, `Width`; **2** `DragIcon`, `MouseIcon`; **3** `HideSelection`, `MultiLine`, `Name`, `ScrollBars`; **4** `hWnd`; **5** `Refresh`; **6** `Index`; **7** `Parent`; **8** `Container`; **9** `FontName`; **10** `ZOrder`; **11** `Move`; **12** `Clear`; **13** `AddItem`; **14** `RemoveItem`; **15** `_Default`; **16** `Font`; **17** `SetFocus`; **18** `DataFormat`; **19** `DataSource`.
- **Timer:** **1** `Enabled`, `Interval`, `Tag`; **3** `Name`; **6** `Index`; **7** `Parent`; **12** `Clear`; **13** `AddItem`; **14** `RemoveItem`; **15** `_Default`.
- **VScrollBar:** **1** `CausesValidation`, `DragMode`, `Enabled`, `Height`, `HelpContextID`, `LargeChange`, `Left`, `Max`, `Min`, `MousePointer`, `SmallChange`, `TabIndex`, `TabStop`, `Tag`, `Top`, `Value`, `Visible`, `WhatsThisHelpID`, `Width`; **2** `DragIcon`, `MouseIcon`; **3** `Name`; **4** `hWnd`; **5** `Refresh`; **6** `Index`; **7** `Parent`; **8** `Container`; **10** `ZOrder`; **11** `Move`; **12** `Clear`; **13** `AddItem`; **14** `RemoveItem`; **15** `_Default`; **17** `SetFocus`; **26** `RightToLeft`.

**What depends on the machine or the setup:** row 9's 380s are values out of range for the empty control probed. `Path`, `Drive` and
`FileName` given `1` are 76, 68 and 53, since no such place existed. `RightToLeft` is 7 on a Windows without right-to-left support.

### A form's and a class's own members

`F As Integer`, `T As String`, `D As Date`, `V As Variant`, `O As Object` and `C As Collection` are Public variables. A form and a class
gave the same answers but where a cell says otherwise. "Collection object" means the call works with `Set`, or inside
`TypeName`. A plain `v =` then raises that object's own error, 450 for a Collection.

**What `O As Object` answers, by what it holds:**

| Call type | Argument | a Collection | Form1 | a class with a default | a Label | an array | Nothing |
|---|---|---|---|---|---|---|---|
| Get | none | Collection object | Form1 object | Integer 42 | String Cap | Nothing | Nothing |
| Get | `1` | 438 | String Txt | 451 | 344 | 438 | 438 |
| Get | `1, 2` | 438 | 344 | 451 | 344 | 438 | 438 |
| Get | `"x"` | 438 | 730 | 451 | 344 | 438 | 438 |
| Get | `Form1` | 438 | 13 | 451 | 344 | 438 | 438 |
| Get | `Nothing` | 438 | 13 | 451 | 344 | 438 | 438 |
| Get | a class with a default | 438 | Integer 0 | 451 | 344 | 438 | 438 |
| 3 | none | Collection object | Form1 object | Integer 42 | String Cap | Nothing | Nothing |
| 3 | `1` | String one | String Txt | 451 | 344 | 438 | 438 |
| 3 | `1, 2` | 450 | 344 | 451 | 344 | 438 | 438 |
| 3 | `"x"` | 5 | 730 | 451 | 344 | 438 | 438 |
| 3 | `Form1` | 13 | 13 | 451 | 344 | 438 | 438 |
| 3 | `Nothing` | 13 | 13 | 451 | 344 | 438 | 438 |
| 3 | a class with a default | 9 | Integer 0 | 451 | 344 | 438 | 438 |
| Let | none | 446 | 446 | 446 | 446 | 446 | 446 |
| Let | `1` | 438 | 438 | ok | ok | 91 | 91 |
| Let | `1, 2` | 438 | ok | 451 | 344 | 438 | 438 |
| Let | `"x"` | 438 | 730 | ok | ok | 91 | 91 |
| Let | `Form1` | 450 | 450 | 450 | 450 | 91 | 91 |
| Let | `Nothing` | 91 | 91 | 91 | 91 | 91 | 91 |
| Let | a Collection | 450 | 450 | 450 | 450 | 91 | 91 |
| Let | a class with a default | 438 | 438 | ok | ok | 91 | 91 |
| Set | none | 446 | 446 | 446 | 446 | 446 | 446 |
| Set | `1` | 13 | 13 | 13 | 13 | 13 | 13 |
| Set | `1, 2` | 438 | 344 | 450 | 438 | 438 | 438 |
| Set | `"x"` | 13 | 13 | 13 | 13 | 13 | 13 |
| Set | `Form1` | ok | ok | ok | ok | ok | ok |
| Set | `Nothing` | ok | ok | ok | ok | ok | ok |
| Set | a Collection | ok | ok | ok | ok | ok | ok |
| Set | a class with a default | ok | ok | ok | ok | ok | ok |
| Method | none | 438 | 438 | 438 | 438 | 438 | 438 |
| Method | `1` | 438 | 438 | 438 | 438 | 438 | 438 |
| Method | `1, 2` | 438 | 438 | 438 | 438 | 438 | 438 |
| Method | `"x"` | 438 | 438 | 438 | 438 | 438 | 438 |
| Method | `Form1` | 438 *(class: 13)* | 438 *(class: 13)* | 438 *(class: 13)* | 438 *(class: 13)* | 438 *(class: 13)* | 438 *(class: 13)* |
| Method | `Nothing` | 438 *(class: 13)* | 438 *(class: 13)* | 438 *(class: 13)* | 438 *(class: 13)* | 438 *(class: 13)* | 438 *(class: 13)* |
| Method | a class with a default | 438 | 438 | 438 | 438 | 438 | 438 |

**What `V As Variant` answers:**

| Call type | Argument | a Collection | Form1 | a class with a default | a Label | an array | Nothing |
|---|---|---|---|---|---|---|---|
| Get | none | Collection object | Form1 object | Integer 42 | String Cap | an array | Nothing |
| Get | `1` | 438 | String Txt | 451 | 344 | 451 | 438 |
| Get | `1, 2` | 438 | 344 | 451 | 344 | 451 | 438 |
| Get | `"x"` | 438 | 730 | 451 | 344 | 451 | 438 |
| Get | `Form1` | 438 | 13 | 451 | 344 | 451 | 438 |
| Get | `Nothing` | 438 | 13 | 451 | 344 | 451 | 438 |
| Get | a class with a default | 438 | Integer 0 | 451 | 344 | 451 | 438 |
| 3 | none | Collection object | Form1 object | Integer 42 | String Cap | an array | Nothing |
| 3 | `1` | String one | String Txt | 451 | 344 | 451 | 438 |
| 3 | `1, 2` | 450 | 344 | 451 | 344 | 451 | 438 |
| 3 | `"x"` | 5 | 730 | 451 | 344 | 451 | 438 |
| 3 | `Form1` | 13 | 13 | 451 | 344 | 451 | 438 |
| 3 | `Nothing` | 13 | 13 | 451 | 344 | 451 | 438 |
| 3 | a class with a default | 9 | Integer 0 | 451 | 344 | 451 | 438 |
| Let | none | 446 | 446 | 446 | 446 | 446 | 446 |
| Let | `1` | ok | ok | ok | ok | ok | ok |
| Let | `1, 2` | 438 | ok | 451 | 344 | 451 | 438 |
| Let | `"x"` | ok | ok | ok | ok | ok | ok |
| Let | `Form1` | 450 | 450 | 450 | 450 | 450 | 450 |
| Let | `Nothing` | 91 | 91 | 91 | 91 | 91 | 91 |
| Let | a Collection | 450 | 450 | 450 | 450 | 450 | 450 |
| Let | a class with a default | ok | ok | ok | ok | ok | ok |
| Set | none | 446 | 446 | 446 | 446 | 446 | 446 |
| Set | `1` | 13 | 13 | 13 | 13 | 13 | 13 |
| Set | `1, 2` | 438 | 344 | 450 | 438 | 451 | 438 |
| Set | `"x"` | 13 | 13 | 13 | 13 | 13 | 13 |
| Set | `Form1` | ok | ok | ok | ok | ok | ok |
| Set | `Nothing` | ok | ok | ok | ok | ok | ok |
| Set | a Collection | ok | ok | ok | ok | ok | ok |
| Set | a class with a default | ok | ok | ok | ok | ok | ok |
| Method | none | 438 | 438 | 438 | 438 | 438 | 438 |
| Method | `1` | 438 | 438 | 438 | 438 | 438 | 438 |
| Method | `1, 2` | 438 | 438 | 438 | 438 | 438 | 438 |
| Method | `"x"` | 438 | 438 | 438 | 438 | 438 | 438 |
| Method | `Form1` | 438 *(class: 13)* | 438 *(class: 13)* | 438 *(class: 13)* | 438 *(class: 13)* | 438 *(class: 13)* | 438 *(class: 13)* |
| Method | `Nothing` | 438 *(class: 13)* | 438 *(class: 13)* | 438 *(class: 13)* | 438 *(class: 13)* | 438 *(class: 13)* | 438 *(class: 13)* |
| Method | a class with a default | 438 | 438 | 438 | 438 | 438 | 438 |

**`C`, holding a Collection, and the plain variables:**

| Call type | Argument | `C` | `T` | `D` | `F` |
|---|---|---|---|---|---|
| Get | none | Collection object | String t | Date 01/01/1900 | Integer 5 |
| Get | `1` | 438 | 451 | 451 | 451 |
| Get | `1, 2` | 438 | 451 | 451 | 451 |
| Get | `"x"` | 438 | 451 | 451 | 451 |
| Get | `Form1` | 438 | 451 | 451 | 451 |
| Get | `Nothing` | 438 | 451 | 451 | 451 |
| Get | a class with a default | 438 | 451 | 451 | 451 |
| 3 | none | Collection object | String t | Date 01/01/1900 | Integer 5 |
| 3 | `1` | String one | 451 | 451 | 451 |
| 3 | `1, 2` | 450 | 451 | 451 | 451 |
| 3 | `"x"` | 5 | 451 | 451 | 451 |
| 3 | `Form1` | 13 | 451 | 451 | 451 |
| 3 | `Nothing` | 13 | 451 | 451 | 451 |
| 3 | a class with a default | 9 | 451 | 451 | 451 |
| Let | none | 446 | 446 | 446 | 446 |
| Let | `1` | 438 | ok | ok | ok |
| Let | `1, 2` | 438 | 451 | 451 | 451 |
| Let | `"x"` | 438 | ok | 13 | 13 |
| Let | `Form1` | 450 | 13 | 13 | 13 |
| Let | `Nothing` | 91 | 13 | 13 | 13 |
| Let | a Collection | 450 | 13 | 13 | 13 |
| Let | a class with a default | 438 | ok | ok | ok |
| Set | none | 446 | 446 | 446 | 446 |
| Set | `1` | 13 | 451 | 451 | 451 |
| Set | `1, 2` | 438 | 451 | 451 | 451 |
| Set | `"x"` | 13 | 451 | 451 | 451 |
| Set | `Form1` | 13 | 451 | 451 | 451 |
| Set | `Nothing` | ok | 451 | 451 | 451 |
| Set | a Collection | ok | 451 | 451 | 451 |
| Set | a class with a default | 13 | 451 | 451 | 451 |
| Method | none | 438 | 438 | 438 | 438 |
| Method | `1` | 438 | 438 | 438 | 438 |
| Method | `1, 2` | 438 | 438 | 438 | 438 |
| Method | `"x"` | 438 | 438 | 438 | 438 |
| Method | `Form1` | 438 *(class: 13)* | 438 *(class: 13)* | 438 *(class: 13)* | 438 *(class: 13)* |
| Method | `Nothing` | 438 *(class: 13)* | 438 *(class: 13)* | 438 *(class: 13)* | 438 *(class: 13)* |
| Method | a class with a default | 438 | 438 | 438 | 438 |

- **An argument a variable doesn't take is an index into its value.** A value that isn't an object is 451, an array included. Nothing
  is 438. A Collection answers it only under call type 3, which can call its `Item`.
- **A Method call never finds a variable:** 438. On a class, one argument that's a form or Nothing is 13 instead.

**Property procedures.** `TG(a)` and `OG(Optional a = 3)` return their argument, `AG` an array and `CG` a Collection. None has a Let or
a Set. `SV` is a Property Set of a Variant alone, and `TS(a, x As Object)` one of an object:

| Call type | Argument | `TG` | `OG` | `AG` | `CG` | `SV` | `TS` |
|---|---|---|---|---|---|---|---|
| Get | none | 449 | Integer 3 | an array | Collection object | 450 | 450 |
| Get | `1` | Integer 1 | Integer 1 | 451 | 438 | 450 | 450 |
| Get | `1, 2` | 450 | 450 | 451 | 438 | 450 | 450 |
| Get | `"x"` | String x | String x | 451 | 438 | 450 | 450 |
| Get | `Form1` | 450 | 450 | 451 | 438 | 450 | 450 |
| Get | `Nothing` | 91 | 91 | 451 | 438 | 450 | 450 |
| Get | a class with a default | Integer 9 | Integer 9 | 451 | 438 | 450 | 450 |
| 3 | none | 449 | Integer 3 | an array | Collection object | 450 | 450 |
| 3 | `1` | Integer 1 | Integer 1 | 451 | String one | 450 | 450 |
| 3 | `1, 2` | 450 | 450 | 451 | 450 | 450 | 450 |
| 3 | `"x"` | String x | String x | 451 | 5 | 450 | 450 |
| 3 | `Form1` | 450 | 450 | 451 | 13 | 450 | 450 |
| 3 | `Nothing` | 91 | 91 | 451 | 13 | 450 | 450 |
| 3 | a class with a default | Integer 9 | Integer 9 | 451 | 9 | 450 | 450 |
| Let | none | 446 | 446 | 446 | 446 | 446 | 446 |
| Let | `1` | 450 | 450 | 451 | 438 | 450 | 450 |
| Let | `1, 2` | 451 | 451 | 451 | 438 | 450 | 450 |
| Let | `"x"` | 450 | 450 | 451 | 438 | 450 | 450 |
| Let | `Form1` | 450 | 450 | 451 | 438 | 450 | 450 |
| Let | `Nothing` | 450 | 450 | 451 | 438 | 450 | 450 |
| Let | a Collection | 450 | 450 | 451 | 438 | 450 | 450 |
| Let | a class with a default | 450 | 450 | 451 | 438 | 450 | 450 |
| Set | none | 446 | 446 | 446 | 446 | 446 | 446 |
| Set | `1` | 450 | 450 | 450 | 450 | ok | 449 |
| Set | `1, 2` | 450 | 450 | 450 | 450 | 450 | 13 |
| Set | `"x"` | 450 | 450 | 450 | 450 | ok | 449 |
| Set | `Form1` | 450 | 450 | 450 | 450 | ok | 449 |
| Set | `Nothing` | 450 | 450 | 450 | 450 | ok | 449 |
| Set | a Collection | 450 | 450 | 450 | 450 | ok | 449 |
| Set | a class with a default | 450 | 450 | 450 | 450 | ok | 449 |
| Method | none | 450 | 450 | 450 | 450 | 450 | 450 |
| Method | `1` | 450 | 450 | 450 | 450 | 450 | 450 |
| Method | `1, 2` | 450 | 450 | 450 | 450 | 450 | 450 |
| Method | `"x"` | 450 | 450 | 450 | 450 | 450 | 450 |
| Method | `Form1` | 450 | 450 | 450 | 450 | 450 | 450 |
| Method | `Nothing` | 450 | 450 | 450 | 450 | 450 | 450 |
| Method | a class with a default | 450 | 450 | 450 | 450 | 450 | 450 |

**Functions.** `PA(ParamArray r())` returns the count, `OA(Optional a = 4)` its argument, `CF` a Collection and `AF` an array. `Nope` doesn't
exist:

| Call type | Argument | `PA` | `OA` | `CF` | `AF` | `Nope` |
|---|---|---|---|---|---|---|
| Get | none | 450 | 450 | 450 | 450 | 438 |
| Get | `1` | 450 | 450 | 450 | 450 | 438 |
| Get | `1, 2` | 450 | 450 | 450 | 450 | 438 |
| Get | `"x"` | 450 | 450 | 450 | 450 | 438 |
| Get | `Form1` | 450 | 450 | 450 | 450 | 438 |
| Get | `Nothing` | 450 | 450 | 450 | 450 | 438 |
| Get | a class with a default | 450 | 450 | 450 | 450 | 438 |
| 3 | none | Long 0 | Integer 4 | Collection object | an array | 438 |
| 3 | `1` | Long 1 | Integer 1 | String one | 451 | 438 |
| 3 | `1, 2` | Long 2 | 450 | 450 | 451 | 438 |
| 3 | `"x"` | Long 1 | String x | 5 | 451 | 438 |
| 3 | `Form1` | Long 1 | 450 | 13 | 451 | 438 |
| 3 | `Nothing` | Long 1 | 91 | 13 | 451 | 438 |
| 3 | a class with a default | Long 1 | Integer 9 | 9 | 451 | 438 |
| Let | none | 446 | 446 | 446 | 446 | 446 |
| Let | `1` | 450 | 450 | 450 | 450 | 438 |
| Let | `1, 2` | 450 | 450 | 450 | 450 | 438 |
| Let | `"x"` | 450 | 450 | 450 | 450 | 438 |
| Let | `Form1` | 450 | 450 | 450 | 450 | 438 |
| Let | `Nothing` | 450 | 450 | 450 | 450 | 438 |
| Let | a Collection | 450 | 450 | 450 | 450 | 438 |
| Let | a class with a default | 450 | 450 | 450 | 450 | 438 |
| Set | none | 446 | 446 | 446 | 446 | 446 |
| Set | `1` | 450 | 450 | 450 | 450 | 438 |
| Set | `1, 2` | 450 | 450 | 450 | 450 | 438 |
| Set | `"x"` | 450 | 450 | 450 | 450 | 438 |
| Set | `Form1` | 450 | 450 | 450 | 450 | 438 |
| Set | `Nothing` | 450 | 450 | 450 | 450 | 438 |
| Set | a Collection | 450 | 450 | 450 | 450 | 438 |
| Set | a class with a default | 450 | 450 | 450 | 450 | 438 |
| Method | none | Long 0 | Integer 4 | 450 | an array | 438 |
| Method | `1` | Long 1 | Integer 1 | 450 | 450 | 438 |
| Method | `1, 2` | Long 2 | 450 | 450 | 450 | 438 |
| Method | `"x"` | Long 1 | String x | 450 | 450 | 438 |
| Method | `Form1` | Long 1 | 450 | 450 | 450 | 438 |
| Method | `Nothing` | Long 1 | 91 | 450 | 450 | 438 |
| Method | a class with a default | Long 1 | Integer 9 | 450 | 450 | 438 |

### A late-bound value: True is "-1", and Null is 13 (2026-12-22, #7569, `/make`, native and p-code, SP6)

**The question.** `CallByName Label1, "Caption", VbLet, True` stored `-1`. Is that `CallByName`, or anything late-bound? (hexide-docs,
sitting 9. 47 values given to eight properties and the default, through each way of reaching a control or a form.)

| Reached through | `Caption = True`, `False` | `Tag = Null` |
|---|---|---|
| `Label1`, `Form1.Label1`, or a variable `As Label` | `True`, `False` | 94 |
| `As Object`, `As Variant`, `As Control`; `Controls("Label1")`; `With` an Object | **`-1`, `0`** | **13** |
| `f!Label1` and `f.Label1`, with `f As Form` | **`-1`, `0`** | **13** |
| `CallByName` | **`-1`, `0`** | **13** |
| the form's own `Caption`, through `Form1`, `As Form1` or `As Form` | `True`, `False` | 94 |
| the form's own, through `As Object` | **`-1`, `0`** | **13** |

- **It's late binding, not `CallByName`.** The String `"True"` stays `True` everywhere.
- **Null is 13 late-bound on every property,** a number's included: `o.Left = Null` is 13 and `Label1.Left = Null` 94.

### What Font takes (2026-12-23, #7569, `/make`, native and p-code, SP6)

On a TextBox, a Label and a form alike:

| Value | `VbSet`, or `Set o.Font =` | `VbLet`, or `o.Font =` |
|---|---|---|
| a Font | taken | taken |
| a String, a number, Empty | 13 | taken as the font's name |
| a TextBox | 13 | taken: its Text is the name |
| an empty picture | 13 | taken |
| Nothing | **380** | 13 |
| Null | 13 | 13 |

A name Windows doesn't have, `1` or an empty one, read back as `Arial`. (`Set o.Font =` was run with a Font, a TextBox, Nothing and an
empty picture only.)
