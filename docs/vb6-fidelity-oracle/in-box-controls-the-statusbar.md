## In-box controls: the StatusBar (2026-10-26, #1087)

**The probes.** VB6 SP6 (6.00.9782), with MSCOMCTL.OCX 6.01.9782, the library and `Object=` line of [In-box controls: the
ProgressBar](in-box-controls-the-progressbar.md). Every build was made with `/make` as native code and as p-code, and
the two logged the same lines throughout.
- **Run time:** a Sub Main showing a 6000×4500-twip form holding one StatusBar, at its defaults, aligned to the bottom. It
  is driven late-bound under `On Error Resume Next`, logging values with their `TypeName`, or the error.
  - It ran in session 0 and again on the guest's console, with the same lines except four AutoSize widths, given below
    from the console.
  - A second program, on the console, held eight panels, one of each Style. The agent clicked them with real mouse
    clicks and logged every event, and the screen was captured.
- **The files:** a hand-written form holding two configured StatusBars was opened in VB6's IDE, made dirty and saved.
  The toolbox double-click is the ImageList entry's ([In-box controls: the ImageList](in-box-controls-the-imagelist.md)).

### The control

- **Its members,** from the type library:
  - SimpleText, Style (0 sbrNormal, 1 sbrSimple), Panels, ShowTips, Enabled, Font;
  - MousePointer, MouseIcon, OLEDropMode, hWnd;
  - the methods Refresh and OLEDrag.
- **Its events:**
  - **PanelClick(Panel)** and **PanelDblClick(Panel)**;
  - MouseDown, MouseMove, MouseUp, Click and DblClick;
  - the OLE drag events.
- **Panels** has Count, `Add([Index], [Key], [Text], [Style], [Picture])`, Item, Remove and Clear.
- **A Panel** has Alignment, AutoSize, Bevel, Enabled, Index, Key, Left, MinWidth, Picture, Style, Tag, Text,
  ToolTipText, Visible and Width. **Its default member is Text**: `v = Panels(1)` reads it, and `Panels(1) = "x"` sets
  it.
- **`TypeName`:** `StatusBar`, its Panels **`IPanels`**, and a panel **`IPanel`**.

### Defaults

| Read | Logged |
|---|---|
| Style, SimpleText | `0`, empty, a Long and a String |
| ShowTips, Enabled | `True`, `True` |
| MousePointer, OLEDropMode | `0`, `0`, Longs |
| Font | MS Sans Serif 8.25 |
| Align | `2`, an Integer: bottom |
| Left, Top, Width, Height | 0, 4125, 6000 and 375, Singles |
| TabIndex | `0`, an Integer |
| TabStop | 438: it has none |
| Index | 343 |
| Tag, ToolTipText | empty Strings |
| Panels.Count | 1: a new StatusBar holds one panel |

**The one panel, and any panel `Add` makes with no arguments:**

| Property | Value |
|---|---|
| Index | 1 |
| Key, Text, ToolTipText, Tag | empty |
| Width, MinWidth | 1440 and 1440 twips |
| Left | 14.74016 |
| AutoSize, Alignment, Style | 0, Longs |
| Bevel | 1, inset |
| Enabled, Visible | True |
| Picture | Nothing |

Lengths come back with fractions, such as 2000.126 for 2000. Panel lengths go through HIMETRIC and back, so each is the
nearest whole HIMETRIC in twips.

**What each reads back as,** by `TypeName`, native and p-code alike:
- **Integer:** `Panels.Count`, also after `Clear` when it is 0, and a panel's Index.
- **Single:** Width, MinWidth and Left.
- **Long:** AutoSize, Alignment, Bevel and Style, and the bar's Style.
- **Boolean:** Enabled, Visible and the bar's ShowTips.
- **String:** Key, Text, an unset Tag and SimpleText.

### Panels

The same family of errors as the ImageList's ListImages:
- **Add:**
  - a duplicate key is **35602**;
  - a key that reads as a number, `"5"`, is **35603**;
  - Index 0 or past Count + 1 is **35600**;
  - a Style past 7 is **380**.
- Add accepts an empty key, a Picture, and no arguments at all.
- **Lookup:**
  - `Panels("missing")` and `("5")` are **35601**;
  - `("")` is 35603;
  - `(0)` and `(99)` are 35600;
  - `(1.5)` and `(2.5)` are both 2: half to even.
- **Remove** by key or index shifts the rest down, with the same errors. **Clear** leaves no panels at all.
- `Panels.Count = 1` and `Set Panels = Nothing` are 383.

### A panel's properties

| Assignment | Logged |
|---|---|
| Alignment 0 to 2, Bevel 0 to 2, Style 0 to 7, AutoSize 0 to 2 | no error. One past the last of each is **380**, and the property is left as it was |
| `Width = 0`, `= -5`, `MinWidth = 0`, `= -5` | 380: both must be positive |
| `Left = 100`, `Index = 1` | **383**, read-only |
| `Key =` another's key | 35602 |
| `Text = 42` | `42`, a String |
| Text of 300 characters | kept whole |
| `Set Tag = StatusBar1` | **35700**, "Circular object referencing is not allowed" |
| `Visible = False` | the panel takes no space. The next panel moves to its Left |
| `Enabled = False`, `Set Picture = …`, `= Nothing`, `ToolTipText = "tip"` | no error |

- **Setting MinWidth sets Width to the same value**, downwards as well as up. MinWidth 2500 made Width 2500, and later
  MinWidth 500 made a Width of 1000 into 500.
- **Setting Width ignores MinWidth on a panel that isn't AutoSize:**
  - Width 1000 with MinWidth 2500 raised nothing.
  - It read back 1000 after DoEvents and Refresh.
  - The next panel was laid out after it.
- **Setting AutoSize recomputes Width,** and setting it back to 0 keeps what it computed.
- **Style doesn't change Text.** A panel of any Style reads back the Text it was given.

### The bar

- **`Style = 1`, simple, shows SimpleText across the whole bar.** The panels are kept, and their Left and Width still
  read back. `Style = 2` is 380.
- **Align 1 puts it at the top, Top 0.** Align 0 leaves it where it is.
- **Height can be set:** Height 600 kept through Align 2 put it at Top 3900.

### Where the bar goes when an ordinary form is resized (2026-12-22, `/make`, native and p-code, SP6)

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-22 (hexide-int). The two builds logged the same lines. Five projects, each an ordinary form with a 6000 by 4005 twip client and one StatusBar, `Stb`,
375 high with one panel. Each step read the client, the bar's properties and its window's rectangle (`GetWindowRect`),
straight after the statement and again after `DoEvents`. A `Form_Resize` handler made the same reads.

The bar saved at the bottom, `Align = 2`. Its `Left` was always 0:

| Step | Client | `Top` | `Width` | `Height` |
|---|---|---|---|---|
| in `Form_Load` | 6000 by 4005 | 3630 | 6000 | 375 |
| in `Form_Load`: `Me.Width = Me.Width + 300` | 6300 by 4005 | 3630 | 6300 | 375 |
| in `Form_Load`: `Me.Height = Me.Height + 300` | 6300 by 4305 | 3930 | 6300 | 375 |
| `Me.Show` | 6300 by 4305 | 3930 | 6300 | 375 |
| `Me.Width = Me.Width + 1500` | 7800 by 4305 | 3930 | 7800 | 375 |
| `Me.Height = Me.Height + 600` | 7800 by 4905 | 4530 | 7800 | 375 |
| `Me.Move`, 3000 narrower and 900 shorter | 4800 by 4005 | 3630 | 4800 | 375 |
| `MoveWindow`, 100 by 60 pixels larger | 6300 by 4905 | 4530 | 6300 | 375 |
| `Stb.Visible = False` | 6300 by 4905 | 4530 | 6300 | 375 |
| `Me.Move`, 600 wider and taller, the bar hidden | 6900 by 5505 | 4530 | 6900 | 375 |
| `Stb.Visible = True` | 6900 by 5505 | 5130 | 6900 | 375 |
| `Me.WindowState = 2` | 15360 by 10575 | 10200 | 15360 | 375 |
| `Me.WindowState = 0` | 6900 by 5505 | 5130 | 6900 | 375 |
| `Stb.Height = 600` | 6900 by 5505 | 4905 | 6900 | 600 |
| `Stb.Width = 1000`: **387** | 6900 by 5505 | 4905 | 6900 | 600 |
| `Stb.Top = 0` | 6900 by 5505 | 4905 | 6900 | 600 |
| `Stb.Align = 1` | 6900 by 5505 | 0 | 6900 | 600 |
| `Me.Height = Me.Height + 300` | 6900 by 5805 | 0 | 6900 | 600 |
| `Stb.Align = 0` | 6900 by 5805 | 0 | 6900 | 600 |
| `Me.Width = Me.Width + 300` | 7200 by 5805 | 0 | 6900 | 600 |
| `Stb.Align = 2` | 7200 by 5805 | 5205 | 7200 | 600 |

`Stb.Width = 1000` is "'Width' property can't be set on this control". `Stb.Top = 0` raised nothing, and did nothing.

- **The bar has moved by the time the statement returns.** No read after `DoEvents` differed from the one before it, and the
  window's rectangle matched the properties in every read.
- **Inside `Form_Resize` it hasn't moved yet.** The client's size is the new one there, but the bar's `Top` and `Width` are
  what they were before the resize, in every one of the handler's reads. So a handler that places a control above the bar with
  `Stb.Top` uses the old `Top`.
- **It's laid out before the form is shown too,** by a size set in `Form_Load`.
- **A hidden bar follows the form's width but not its height.** Its `Top` was brought up to date when it was shown again.
- **`Height` grows it upwards** at the bottom edge.
- **`Align = 0` leaves the bar where it is,** and it stops following the form. `Align = 2` then puts it back, at the form's
  full width.

**The other four projects:**
- **Saved somewhere else,** `Align = 2` with `Left` 300, `Top` 2055 and `Width` 3000: already at 0, 3630 and 6000 wide in
  `Form_Load`, and the same as the table from there (4 steps).
- **At the top,** `Align = 1`: `Top` 0 throughout, and the width follows the form as above (9 steps, to the maximize).
- **On a form with a menu** (4 steps), **and with an `Align = 1` Toolbar** (8 steps): the same numbers as the table. The
  Toolbar's width followed the form in the same way, and hiding the StatusBar did nothing to it. It was saved 420 high with
  no buttons and no `Appearance` line, and read 630 in every step. With the line, such a bar reads 420 ([With the `Appearance`
  line](in-box-controls-the-toolbar.md#with-the-appearance-line-vb6-always-writes)).

**The panel** stayed at `Left` 14.74016 and `Width` 1440 in every read: it has a fixed width.

**Not measured:** a person dragging the form's edge (`MoveWindow` stands in for it here); two bars on one edge; a
minimized form; `Align` 3 or 4; an MDI form, whose rows are in [An MDI form with a menu and aligned
PictureBoxes](an-mdi-form-with-a-menu-and-aligned-pictureboxes.md).

### AutoSize: how the width is shared

Three panels of 1440 twips (96 px) on a bar 6000 twips (400 px) wide, read on the console:
- **Placing:** the first panel's Left is 1 px, and there is 1 px between panels. The last 19 px at the right are kept
  for the size grip.
- **Panel 2 Spring (AutoSize 1):** it took the rest, 2789.858 twips (186 px). Panel 3 then ran to 381 px.
- **Panels 2 and 3 Spring:** 2115.213 each, 141 px.
- **Panel 3's MinWidth raised to 3000:** the bar couldn't fit both springs above their MinWidths. Each fell to its
  MinWidth, 1440 and 3000, and panel 3 ran on into the size grip's 19 px.
- **Panel 1 Contents (AutoSize 2):** it stayed at its MinWidth for the text `panel 1`. Given a much longer text, it
  grew to 2250.142 to fit it.
- **The two springs, with MinWidths 1440 and 100:**
  - They came to 2775.118 and 1434.898. Each is its MinWidth plus the same extra, 1335.118.
  - With the longer Contents text they were 2369.764 and 1029.543, again an equal extra over each MinWidth.
  - So **springs share what is left equally, above their own MinWidths.**
- **Two fixed panels of 5000 on the 6000 bar:** they kept their widths, and the third ran on past the edge, at Left
  10035. Nothing is squeezed.
- **The form made 1500 twips wider,** after the two fixed panels: the spring, held at its MinWidth of 1440 until then,
  grew to 2069.858, the room the wider bar left, and nothing else moved.
- **Session 0 differed:** wherever there was one spring, or springs with unequal MinWidths, it gave each spring 1 px
  (about 15 twips) more than the console did. The console is the one to follow.

### Events

Real clicks on the console, centred on each panel, in the order each fired:

| Action | Events |
|---|---|
| Click on panel 1 | MouseDown (button 1), **PanelClick 1**, MouseUp, Click |
| Double-click on panel 2 | MouseDown, PanelClick 2, MouseUp, Click, DblClick, **PanelDblClick 2**, MouseUp |
| Right-click on panel 3 | MouseDown (button 2), **PanelClick 3**, MouseUp, Click |
| Click on the size grip | nothing |
| Style 1, then a click where panel 1 was | MouseDown, MouseUp, Click: **no PanelClick** |
| Style 1, then a double-click | MouseDown, MouseUp, Click, DblClick, MouseUp: **no PanelDblClick** |

- **PanelClick comes between MouseDown and MouseUp**, for either button.
- **A right click raises PanelClick and Click as a left one does.**
- **MouseDown's x and y are twips from the bar's own top-left:** 300, 180 at the centre of a panel whose Left is 14.74
  and Width 566.93.

### Drawing

Read from the console's screen, eight panels with Text `T0` to `T7`:
- **Style 0** draws its Text.
- **Styles 1 to 4 (Caps, Num, Ins and Scrl) draw the panel's own Text**:
  - black while the key's toggle is on and greyed while it is off;
  - with empty Text they draw nothing, in either state, with no CAPS or NUM of their own.

  The probe turned Caps, Num, Insert and Scroll Lock on and back off to see it. Each panel followed its own key.
- **Style 7, Kana,** stayed greyed: this keyboard has no Kana key.
- **Style 5, Time,** drew `20:58` and **Style 6, Date,** drew `26/10/2026`, the en-GB short time and date, whatever the
  Text.
- **Simple style** drew SimpleText from the bar's left edge, over the whole width, with the size grip still at the right.

### The files

VB6's save of the hand-written form:

```
   Begin MSComctlLib.StatusBar StatusBar1 
      Align           =   2  'Align Bottom
      Height          =   375
      Left            =   0
      TabIndex        =   0
      Top             =   4125
      Width           =   6000
      _ExtentX        =   10583
      _ExtentY        =   661
      _Version        =   393216
      BeginProperty Panels {8E3867A5-8586-11D1-B16A-00C0F0283628} 
         NumPanels       =   4
         BeginProperty Panel1 {8E3867AB-8586-11D1-B16A-00C0F0283628} 
            AutoSize        =   1
            Object.Width           =   4916
            MinWidth        =   1000
            Text            =   "Ready"
            TextSave        =   "Ready"
            Key             =   "status"
            Object.Tag             =   "t1"
            Object.ToolTipText     =   "tip1"
         EndProperty
         BeginProperty Panel2 {8E3867AB-8586-11D1-B16A-00C0F0283628} 
            Style           =   6
            Alignment       =   1
            Bevel           =   2
            TextSave        =   "26/10/2026"
         EndProperty
         BeginProperty Panel3 {8E3867AB-8586-11D1-B16A-00C0F0283628} 
            Style           =   1
            Enabled         =   0   'False
         EndProperty
         BeginProperty Panel4 {8E3867AB-8586-11D1-B16A-00C0F0283628} 
            AutoSize        =   2
            Object.Visible         =   0   'False
            Text            =   "x"
         EndProperty
      EndProperty
   End
```

- **A panel's `Object.Width` and `MinWidth` are HIMETRIC, not twips.** A form whose panels said `Object.Width = 1000`
  and `MinWidth = 1000` ran with each panel 566.9291 twips wide, which is 1000 HIMETRIC. A default panel, with no
  Width line, is 1440 twips, 2540 HIMETRIC.
- **A Spring panel's `Object.Width` is rewritten from the designer's layout.** The probe wrote 3000, and VB6 saved
  4916.
- **The panel names VB6 uses** are those above. The hand-written `Visible` came back as `Object.Visible`, and each
  `Object.` name is padded as though it had no prefix, as the ImageList's `Object.Tag` is.
  - Within each panel the order is as the save shows.
  - No panel held every property, so where Style falls against AutoSize, or Enabled against Text, isn't pinned.
- **TextSave is the panel's displayed text when saved.** The Date panel gained `TextSave = "26/10/2026"`.
  - The Ready panel kept the `TextSave` the probe had written.
  - The Caps panel and the invisible panel got none.
  - Whether VB6 writes one for a plain text panel the probe gave no TextSave wasn't measured.
- **A panel at every default is an empty `BeginProperty Panel1 … EndProperty`.**
- **A panel's Picture is written first in its block, as an `.frx` reference.** The record is the ImageList's: a
  4-byte length, StdPicture's CLSID, `lt\0\0`, a 4-byte size, then the picture file as it is.
  - A form was written by hand with a bitmap on one panel and an icon on another, each line after Text. VB6 loaded it
    with no log and saved it again.
  - The `.frx` it wrote was byte for byte the hand-written one.
  - The `Picture` lines moved to the top of their panels:

  ```
         BeginProperty Panel1 {8E3867AB-8586-11D1-B16A-00C0F0283628} 
            Picture         =   "Form1.frx":0000
            Text            =   "red"
            TextSave        =   "red"
         EndProperty
         BeginProperty Panel2 {8E3867AB-8586-11D1-B16A-00C0F0283628} 
            Picture         =   "Form1.frx":0352
            Text            =   "icon"
            TextSave        =   "icon"
         EndProperty
  ```

  Built and run, the saved form gave the first panel a Picture of Type 1 and the second one of Type 3, each 423×423
  HIMETRIC. VB6's save is `corpus/inbox-controls/saved/statusbar-picture`.
- **The bar's own properties come after the extents and before `_Version`.** A second bar was kept as written:

  ```
        _ExtentX        =   10583
        _ExtentY        =   661
        Style           =   1
        SimpleText      =   "simple"
        ShowTips        =   0   'False
        _Version        =   393216
  ```
- **Double-clicked from the toolbox** onto a 6000×4500 form, a StatusBar is written as `Align = 2 'Align Bottom`,
  Height 375, Left 0, Width 6000, with one empty panel. It was at Top 2055, mid-form, in the designer. That Top is
  pixel-centred and isn't yet laid out to the bottom.

**Measured since:** `MousePointer`, an explicit Font and `OLEDropMode` follow the Panels block, in that order; see [where VB6 writes a StatusBar's MousePointer](where-vb6-writes-a-richtextboxs-filename-a-statusbars-mousepointer-and-a-pictureboxs-visible.md#where-vb6-writes-a-richtextboxs-filename-a-statusbars-mousepointer-font-and-oledropmode-and-a-pictureboxs-visible-2026-12-12-6860-6861-6862-ide-sp6).

**Measured since:** `Enabled` and `MouseIcon` take their places in that run, as `MousePointer`, `Enabled`, Font, `MouseIcon`, `OLEDropMode`; see [a StatusBar's MouseIcon and Enabled](where-vb6-writes-a-richtextboxs-filename-a-statusbars-mousepointer-and-a-pictureboxs-visible.md#a-statusbars-mouseicon-and-enabled-2026-12-14-6861-ide-sp6).

### The Properties window

Twenty-five rows:
- (About), (Custom), (Name), Align, DragIcon, DragMode, Enabled, Font, Height, Index, Left;
- MouseIcon, MousePointer, Negotiate, OLEDropMode, ShowTips, SimpleText, Style;
- TabIndex, Tag, ToolTipText, Top, Visible, WhatsThisHelpID and Width.

There's no TabStop row, as there's no TabStop member.

### In HexIDE

#1087 part A implements MSComctlLib.StatusBar registration and its Panels/IPanel object model. The default member is
Text; fixed Width/MinWidth and the measured collection/property errors are covered by headless interpreter tests.
The first part B slice implements the newly measured Integer Count/Index and pins the other measured member types.
Spring widths share extra whole pixels above their minimums, keep the 19 px grip, and fall back to minimums on overflow;
fixed overflow and later panel positions are covered headlessly.
Saved panel blocks now load their measured values, with HIMETRIC lengths converted to twips. Panel picture records survive load/save byte for byte and now supply runtime objects. Panels accept another picture, a LoadPicture BMP/ICO file, or Nothing, and draw the picture in normal style. Picture submembers and TypeName refuse until their return types are measured; the recorded numeric values alone do not pin their types.
The rest of part B draws panels, key indicators, time/date, SimpleText and the grip, with the measured mouse/panel event order. Exact text inset/clipping remains unmeasured rendering. Nonempty Contents sizing still refuses rather than guessing a program-visible width; the measured StatusBar forms and picture companions round-trip byte for byte. Non-Windows key indicators follow keys seen by the form, without an initial host lock-state query.
The `statusbar` and `statusbar-picture` saves are now in `corpus/inbox-controls/saved/`. Their raw panel blocks retain TextSave snapshots, field order and picture citations; runtime panel edits do not change the designer model.

### Panels: argument counts, keys by case, conversions, Tag, Picture, a removed panel and lengths (2026-11-19, #4882)

vb6.exe SP6 with MSCOMCTL.OCX 6.01.9782, `/make`, native code and p-code logging the same lines in every row. **The
setup:** a Sub Main loaded and showed Form1, with a bottom-aligned StatusBar1 at its defaults, and drove it late-bound
through `Object` variables under `On Error Resume Next`. A second round added a top-aligned StatusBar2 and a Label1.
Each row started from `Panels.Clear` and one `Panels.Add`, or three where a row says so, and logged the error number
and what was read back afterwards.

**What was overturned, ours:** the obvious guess, from a VB `Collection`, was that keys would compare without case.
They compare exactly. And `Panels.Item()` with its one required argument left out was expected to be 449, "Argument
not optional", as for a procedure; it is 450.

**1. Argument counts, late-bound:**

| Call | vb6.exe |
|---|---|
| `Panels.Add 1, "k", "t", 0, Nothing, 6` | 450, and nothing added |
| `Panels.Item(1, 2)`, `Panels(1, 2)` | 450 |
| `Panels.Remove 1, 2` | 450, and nothing removed |
| `Panels.Clear 1` | 450, and nothing cleared |
| `Panels.Item()`, `Panels.Remove` with no argument | **450**, not 449 |
| `x = Panels.Count(1)` | **451**, "Property let procedure not defined and property get procedure did not return an object" |

**2. Keys compare case-sensitively,** with no folding of any kind:
- `Add , "abc"` then `Add , "ABC"` adds both (3 panels).
- With only "abc", `Panels("ABC")` and `Remove "ABC"` are 35601.
- `Key = "ABC"` on another panel beside "abc" is accepted. A panel keyed "abc" can be re-keyed "ABC".
- é (`ChrW(233)`) and É (`ChrW(201)`) are two keys, so `Panels(ChrW(201))` is 35601 when only é exists. The same holds for "i" and "I", and for "ss" and ß (`ChrW(223)`).

**3. Index conversion.** The rows start from three panels with panel 2 keyed "two". `Item` reads `Panels(x).Key`; `Remove x` and `Add x, "new"` are logged with the keys after.

| `x` | `Panels(x)` and `Remove x` | `Add x, "new"` |
|---|---|---|
| `CDate(2)`, `CCur(2)`, `CDec(2)`, `CByte(2)`, `CLng(2)` | panel 2 | inserted at 2 |
| `CSng(2.5)`, `CSng(1.5)`, `CCur(2.5)`, `CDec(2.5)` | panel 2: half to even | inserted at 2 |
| `True`, `False` | 35600 | 35600 |
| `Empty` | **35601** | **35600** |
| `Null` | **35603** | **13** |
| `1E+10`, `-1E+10`, `2147483647.5` | 35603 | 13 |
| `CVErr(2)` | 35601 | 13 |
| Nothing, `Array(2)` | 35603 | 13 |

Nothing is added or removed on an error.

**4. Enum conversion,** for Style (0 to 7), Alignment, Bevel and AutoSize (each 0 to 2). The table gives what each assignment raised and what the property reads after:

| Value | Raised, then read back |
|---|---|
| `1.5`, `CSng(1.5)`, `CCur(1.5)` | no error, 2 |
| `2.5` | no error, 2: half to even |
| `0.5` | no error, 0 |
| `"1"`, `" 1 "`, `"&H1"`, `CCur(1)`, `CDec(1)` | no error, 1 |
| `False`, `Empty` | no error, 0 |
| `True`, `-1` | **380**; the property keeps its value |
| `"abc"`, `Null`, `CVErr(1)`, Nothing | **13**; keeps its value |
| `2147483648#`, `-2147483649#` | **6**; keeps its value |

`Panels.Add , "n", , x` takes the same values for Style, with the same errors, with one difference: `2147483648#` and `-2147483649#` are **13** there, not 6. A failed Add adds nothing.

**5. Tag holding an object:**
- **Accepted, and the reference kept:**
  - `Set Tag = c` keeps the Collection itself: `p.Tag Is c` is True. After `Set c = Nothing` the panel still holds it, with Count 1.
  - `Form1`, `Form1.Label1` and another StatusBar (`StatusBar2`) are taken too, and so are its Panels, a panel of it, `StatusBar1.Font`, `Form1.Icon` and `Form1.Controls`.
  - A panel of StatusBar2 takes `StatusBar1` as its Tag.
- **35700**, "Circular object referencing is not allowed": the panel's own StatusBar, its Panels, the panel itself, or another panel of the same bar.
- **The same assignment without `Set`:**
  - `Tag = StatusBar1` is 438.
  - `x = p.Tag`, while Tag holds a Collection, is 450.
  - `Tag = "s"` after holding an object replaces it with the String.
- `Set Tag = Nothing` reads back Nothing.

**6. Picture assignment.**
- **`Set Picture =` and `Picture =` (without `Set`) both take a Picture object.**
  - `LoadPicture()` reads back as a Picture with Type 0 and Handle 0. It isn't Nothing.
  - `Form1.Icon` reads back with Type 3 and a non-zero Handle.
- **Anything else is 13, and the panel keeps the picture it had.** That's a Collection, `5`, `"x"`, `Null`, `Empty`, `StatusBar1` or `Label1`. A panel holding nothing still holds Nothing, and one holding the icon still holds it.
- `Set Picture = Nothing` clears it.

**7. A removed panel** (`Set p = Panels(1)`, then `Panels.Remove 1` or `Panels.Clear`):
- **These go on working:**
  - reading Text, Key, Tag, ToolTipText, Style, Alignment, AutoSize, Bevel, Enabled, Visible and Picture, which give the values the panel had;
  - its default member, Text;
  - `TypeName(p)`, `IPanel`;
  - setting Key, Tag (`Set` too) and ToolTipText.
- **These are 35605, "This item's control has been deleted":**
  - reading Index, Width, MinWidth and Left;
  - setting Text, Style, Alignment, AutoSize, Bevel, Enabled, Visible, Width, MinWidth and Picture.
- **A failed Text assignment leaves the old Text:** reading it after `p.Text = "x"` gives "one".
- **A removed panel stays removed:** after `Remove 3` and a new `Add`, `p.Index` is still 35605.
- **The same holds for another StatusBar's removed panel.**

**8. Lengths, Width and MinWidth alike.** MinWidth sets Width to the same value, as main already does (`StatusBarPanels.cs:278`).

| Value | Raised, then read back |
|---|---|
| `"2000"`, `" 2000 "`, `CCur(2000)`, `CDec(2000)` | no error, 2000.126 |
| `CDate(1)` | no error, 1.133858 (2 HIMETRIC) |
| `"abc"`, `Null`, `CVErr(1)`, Nothing, `Array(1)` | **13**; keeps 1440 |
| `Empty`, `True` | **380**; keeps 1440 |
| `0.2`, `0.28` (under half a HIMETRIC) | 380 |
| `0.3` | no error, 0.5669292 (1 HIMETRIC) |
| `36`, `108`, `180`, `252` (63.5, 190.5, 317.5 and 444.5 HIMETRIC) | no error: 35.71654, 107.7165, 179.7165 and 251.7166, so **63, 190, 317 and 444: a tie rounds down**. Not every one: 324 is 572. [The rule](which-values-the-common-controls-take.md#how-a-length-in-twips-is-rounded-2026-12-26-8913-make-native-and-p-code-sp6) |
| `35.5`, `2000.5` | no error: 35.71654, 2000.693 |
| `10000`, `100000`, `120000`, `150000`, `180000`, `200000` | no error: 10000.06, 100000.1, 120000.2, 149999.8, 180000 and 200000.1 |
| `245745` (16383 px) | no error, 245745.1 |
| `245760` (16384 px), `250000`, `300000`, `327675`, `400000`, `491490`, `491505`, `491520`, `1E+6`, `1E+7` | **380**; keeps 1440 |
| `1E+39` | **6**: the Single overflows |

**Above 1E+7 twips, no rule fitted.** [It was found on 2026-12-26](which-values-the-common-controls-take.md#how-a-length-in-twips-is-rounded-2026-12-26-8913-make-native-and-p-code-sp6), and gives all of these:
- accepted: `2E+7`, `5E+7`, `7E+7`, `9E+7`, `1E+8` and `1.5E+8`;
- 380: `1.1E+8`, `1.3E+8`, `1.8E+8`, `2E+8`, `4E+8` to `9E+8`, `1E+9` to `2E+9`, and `1E+30`.

**The first refusal is at 16384 pixels:** 245745 twips (16383 px at 96 DPI) is taken and 245760 (16384 px) is 380, and so is every value measured from there to `1E+7`. **Above that, what resisted explanation:** the accepted and refused values alternate. A guess that the length's HIMETRIC times 96 is computed in 32 bits and wraps, with only a positive pixel count of 16384 or more refused, fits 15 of the 20 values from `2E+7` to `2E+9` (computed, not measured), and would accept `2E+8`, `4E+8`, `6E+8`, `8E+8` and `2E+9`, which are 380. The guess was right but for its upper end: from 2^28 HIMETRIC on, everything is refused.

### In HexIDE (#4882)

On `upstream/main` `b79e59bcb`, every case in this section except the over-range enums, duplicate keys and the
measured index rows refused, citing #4882, in `StatusBarPanels.cs`. The work is briefed on #4882.

### Its Font at run time (2026-12-22, #7585, `/make`, native and p-code, and `/runexit`, SP6)

**The question.** HexIDE round-trips a StatusBar's saved Font, and refuses it at run time. What does a program see?

**The probe** (hexide-docs). A form with two bars, SA with no Font block and SB with Arial 12, bold and underlined, and
a TextBox. The IDE and the EXE agreed in every row.

| Statement | SA | SB |
|---|---|---|
| as loaded | MS Sans Serif 8.25, plain | Arial 12, Bold and Underline True, Weight 700 |
| `TypeName(b.Font)`; `b.Font Is b.Font` | Font; True | the same |
| `Font.Size = 14` | 13.5 | 14.25 |
| `Font.Name`, `Bold`, `Italic`, `Underline`, `Strikethrough`, `Weight` and `Charset`, assigned | each reads back | the same |
| **`FontSize`, `FontName` and `FontBold`,** late-bound | **438** | 438 |
| the same, early-bound | **compile error "Method or data member not found"** | |
| `Set b.Font = Text1.Font`, then `Text1.Font.Size = 20` | the bar follows, at 19.5: they share the object | the same |
| **`Set b.Font = Nothing`** | **no error: MS Sans Serif 8.25** | the same, though it was saved as Arial |
| `Set b.Font = f`, `f` a `New StdFont` | takes it, and follows `f.Size = 16` | the same |
| `b.Font = f`, a Let | no error, unchanged | the same |
| `Set b.Font = Form1` | 13 | 13 |

- **The bar has a `Font` and none of the scalar aliases** the intrinsic controls have.
- **Nothing resets it to the default,** where every intrinsic control and a form raise 380.
- **Its `Height` stayed 375** through every size.

**Not measured:** what the bar draws; a Panel's own font, which the type library doesn't have.

### On a form that is minimized (2026-12-25, #7861, `/make`, native and p-code, SP6)

**The question.** A StatusBar follows its form's edge as the form is resized. What does it do while the form is minimized, when the client area is nothing by nothing? PR #8088 left it open.

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB, 96 dpi, MSCOMCTL.OCX 6.01.9782. `Form1`, 6000 by 4000 inside, has a
StatusBar at the bottom, 375 high, and a PictureBox with `Align = 1`, 400 high. After each statement `DoEvents` ran once. Each pair is Left, Top, and then width by height. Native and p-code logged the same lines.

| Step | Client | StatusBar | PictureBox |
|---|---|---|---|
| shown | 6000 x 4005 | 0,3625 6000 x 375 | 0,0 6000 x 400 |
| minimized | 0 x 0 | 0,3625 6000 x 375 | 0,0 6000 x 400 |
| Height = 500 while minimized | 0 x 0 | 0,-495 0 x 495 | 0,0 0 x 400 |
| box Height = 700 while minimized | 0 x 0 | 0,-495 0 x 495 | 0,0 0 x 700 |
| restored | 6000 x 4005 | 0,3510 6000 x 495 | 0,0 6000 x 700 |
| maximized | 28800 x 17055 | 0,16560 28800 x 495 | 0,0 28800 x 700 |
| minimized again | 0 x 0 | 0,16560 28800 x 495 | 0,0 28800 x 700 |
| restored again | 6000 x 4005 | 0,3510 6000 x 495 | 0,0 6000 x 700 |
| restored | 6000 x 4005 | 0,3625 6000 x 375 | 0,0 6000 x 400 |

- **Minimizing moves neither of them.** Both keep the place and size they had, though the form's `ScaleWidth` and `ScaleHeight` read 0. The form's Resize does run, with those zeros.
- **A height set while it's minimized lays that one out against the empty client:** the StatusBar went to `Top` -495 with a width of 0, and the PictureBox to a width of 0. No error.
- **Restoring or maximizing puts both right.**
- **A form saved with `WindowState = 1`** read 0, 3625 and 6000 by 375 for its StatusBar as soon as it was shown, and the same after it was restored. Its PictureBox read 6015 wide until then, and 6000 after.

**Not measured:** a form minimized by its button; the panels; an MDI form.
