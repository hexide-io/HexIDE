## In-box controls: the Toolbar (2026-10-26, #1088)

**The probes.** VB6 SP6 (6.00.9782), with MSCOMCTL.OCX 6.01.9782, the library and `Object=` line of [In-box controls: the
ProgressBar](in-box-controls-the-progressbar.md). Every build was made with `/make` as native code and as p-code, and
the two logged the same lines. The one exception is the junk Left and Top an invisible button reads back, given below.
- **Run time:** a Sub Main showing a 6000×4500-twip form holding VB6's double-clicked Toolbar, a PictureBox and an
  ImageList. The ImageList is VB6's save of three pictures, red, blue and ico, from [In-box controls: the
  ImageList](in-box-controls-the-imagelist.md). It was driven late-bound under `On Error Resume Next`, as for the
  StatusBar, in session 0.
- **Re-run on the console (2026-11-18, #4768):** the size rows below were rebuilt into one probe and run on the
  guest's console, in the IDE (`/runexit`), p-code and native, and again in session 0, which reproduced them. The
  console's values sit beside session 0's. They follow the rules the later sections measured on the console, Segoe
  UI 9 captions and a 15 px dropdown arrow, and the bar's height depends on its Align, below. HexIDE's live sizes are
  #4802.
- **The files:** a hand-written form holding two configured Toolbars was opened in VB6's IDE, made dirty and saved. The
  second Toolbar's ShowTips was then set to False in the Properties window, by double-clicking its value, and saved
  again. VB6's save is `corpus/inbox-controls/saved/toolbar`.
- **The saved form run again:** the hand-written form and VB6's save were each built and run, reading every property
  back. Their logs were the same.
- **Events:** VB6's save, with event handlers added, run on the guest's console. The agent clicked each button with real
  mouse clicks and logged every event.

### The control

- **Its members,** from the type library:
  - Appearance, AllowCustomize, BorderStyle, ButtonHeight, ButtonWidth, Enabled, ShowTips, Style, TextAlignment,
    Wrappable;
  - ImageList, DisabledImageList, HotImageList, Buttons, Controls;
  - HelpContextID, HelpFile, MousePointer, MouseIcon, OLEDropMode, hWnd;
  - the methods Refresh, Customize, SaveToolbar, RestoreToolbar and OLEDrag.
- **No Font:** reading `Toolbar1.Font` is 438.
- **Its events:**
  - ButtonClick(Button), ButtonMenuClick(ButtonMenu) and ButtonDropDown(Button);
  - Change, Click, DblClick, MouseDown, MouseMove, MouseUp;
  - the OLE drag events.
- **Buttons** has Count, `Add([Index], [Key], [Caption], [Style], [Image])`, Item, Remove and Clear.
- **A Button** has Caption, Description, Enabled, Height, Image, Index, Key, Left, MixedState, Style, Tag,
  ToolTipText, Top, Value, Visible, Width and ButtonMenus. **Its default member is Caption**: `v = Buttons(1)` reads it,
  and `Buttons(1) = "x"` sets it.
- **ButtonMenus** has Count, `Add([Index], [Key], [Text])`, Item, Remove and Clear.
- **A ButtonMenu** has Enabled, Index, Key, Parent, Tag, Text and Visible. Its default member is Text.
- **`TypeName`:**
  - the control is `Toolbar`;
  - its collections and members are `IButtons`, `IButton`, `IButtonMenus` and `IButtonMenu`;
  - Controls is `IControls`.

### Defaults

| Read | Logged |
|---|---|
| Appearance, BorderStyle, Style, TextAlignment | `1`, `0`, `0`, `0`, Longs |
| AllowCustomize, Enabled, ShowTips, Wrappable | `True` each |
| ButtonWidth, ButtonHeight | 345.2604 and 569.7643, Singles: the `.frm`'s 609 and 1005 HIMETRIC |
| HelpContextID, MousePointer, OLEDropMode | `0`, Longs |
| HelpFile | empty |
| Align | `1`, an Integer: top |
| Height, Width | 660 and 6000 |
| ImageList, DisabledImageList, HotImageList | `Nothing` |
| Buttons.Count, Controls.Count | `0`, an Integer, and `0` |
| TabStop, Index | 438, 343 |

**A new button**, from `Add(, "a", "Alpha")`:

| Property | Value |
|---|---|
| Index | 1, an Integer |
| Caption, Key | as given |
| Tag, ToolTipText, Description | empty |
| Enabled, Visible | True |
| MixedState | False |
| Style, Value | 0, Longs |
| Image | 0, an Integer |
| Left, Top | 0 and 30.04725 |
| Width, Height | 510.2362 and 540.2835 in session 0; **569.7638 and 569.7638**, 38 × 38 px, on the console |
| ButtonMenus.Count | 0 |

The bar's ButtonWidth and ButtonHeight became the button's, 510.2362 and 540.2835. Its Height went from 660 to 630.
On the console both became 569.7638, and Height stayed 660. This bar is `Align = 1`, at the top, and **the bar's height
depends on Align.** Three bars side by side on the console (2026-11-18, #4802), the IDE, p-code and native agreeing,
one "Alpha" button each:

| Bar | Style 0: Height, the button's Top | Style 1 |
|---|---|---|
| `Align = 0`, none | 630 and 30.04725: the 38 px buttons + 4 px | 570 and 0: + 0 |
| `Align = 1`, top, or `2`, bottom | 660 and 30.04725: + 6 px | 600 and 0: + 2 |

The `Align = 0` rows are what #2373 measured on its unaligned bars. In session 0, with 36 px buttons, every Style 0 bar
was 630, 6 px over its buttons whatever its Align, and Style 1 was 540 unaligned and 570 aligned.

### Buttons

The same family of errors as the StatusBar's Panels:
- **Add:**
  - a duplicate key is **35602**;
  - a key that reads as a number, `"5"`, is **35603**;
  - Index 0 or past Count + 1 is **35600**;
  - a Style past 5 is **380**;
  - an Image with no ImageList set is **35613**, "ImageList must be initialized before it can be used".
- Add takes an empty key, inserts at an Index, and takes no arguments at all, giving Style 0 and an empty Caption.
- **Lookup:**
  - `Buttons("missing")` and `("5")` are 35601;
  - `("")` is 35603;
  - `(0)` and `(99)` are 35600;
  - `(1.5)` and `(2.5)` are both 2.
- **Remove and Clear:** the same errors. Clear leaves no buttons, and Height stays 630 (660 on the console).
- **Read-only:** `Buttons.Count =` and `Set Buttons =` are 383.

**Each Style's width,** for buttons whose captions fit the bar's ButtonWidth of 510.2362:

| Style | Width |
|---|---|
| 0 default, 1 check, 2 button group | 510.2362; 569.7638 on the console |
| 3 separator | 120.189, 8 px, on the console too |
| 4 placeholder | 0, until its Width is set |
| 5 dropdown | 705.2599: the button and a 13 px arrow. On the console 794.8347, 53 px: 38 and a 15 px arrow |

### A button's properties

| Assignment | Logged |
|---|---|
| Style 0 to 5, Value 0 and 1 | no error. Style 6, and Value 2 or 3, are **380**, and the property is left as it was |
| `Index =`, `Left =`, `Top =`, `Height =` | **383** |
| `Width =` | 383, except on a placeholder, where it is set and the buttons after it move |
| `Key =` another's key | 35602 |
| `Caption = 42` | `42`, a String |
| `MixedState = True`, `Enabled = False` | no error |
| `Visible = False` | the button takes no space. The buttons after it move up into its place, and its own Left and Top read as junk, different between the native and p-code builds (3816850 and 3562380, -4047840 and 3816850), with Width and Height 0 |
| `Set Tag = Toolbar1` | **35700** |

**Check and button group:**
- A check button's Value can be set to 1.
- Setting a group button's Value to 1 clears the one before it in its group.
- Setting the pressed one to 0 leaves none pressed.

### ImageList

| Call | Logged |
|---|---|
| `Set ImageList = Picture1` | **35610**, "Invalid object", and ImageList stays Nothing |
| `ImageList = "ImageList1"`, a Let of a name | **13** |
| `Set ImageList = ImageList1` | no error |
| `Image = 1`, `Image = "blue"` | read back as given: `1` an Integer, `blue` a String |
| `Image = 99`, `Image = "missing"` | 35600 and 35601, and Image is left as it was |
| `Image = 0` | no error |

**While a Toolbar is bound to it, an ImageList can grow but not shrink:**
- `ListImages.Add` works.
- `ListImages.Remove`, of any image, and `ListImages.Clear` are **35617**, "ImageList cannot be modified while another
  control is bound to it".
- MaskColor can be set.
- ImageWidth is 35611, because the list holds images.

**Unbinding:**
- `Set Toolbar1.ImageList = Nothing` works, and **every button's Image becomes 0**.
- The ImageList can then lose images.
- `Image = 1` is 35613 while no ImageList is set.
- Binding the ImageList again leaves Image at 0.

### ButtonMenus

- `ButtonMenus.Add(, "m1", "Menu one")` on a dropdown returns Index 1, with Parent the button. It starts Enabled and
  Visible, with an empty Tag.
- A duplicate key is 35602, `"7"` is 35603, and Index 99 is 35600.
- **A button that isn't a dropdown takes ButtonMenus too,** with no error.
- A menu's Key can be set to `""`, and Remove works by index.

### The bar

| Assignment | Logged |
|---|---|
| Style 0 and 1, TextAlignment 0 and 1 | no error. 2 is **380** for each |
| `TextAlignment = 1`, captions to the right | ButtonHeight became 329.9528, 22 px. **On a bar that has never had a button it stays 569.7643 until the first `Add`**, which makes it 329.9528 (#4768, session 0 and the console alike). "Alpha" is then 870.2363 wide on the console, 58 px, and 810.1418 in session 0, 54, and the bar 420 high, 28 px, in both |
| `ButtonWidth = 1000`, `= 10`, `= 0`, `= -5`, `ButtonHeight = 800` | **no error, and no effect.** They read back the size the buttons' contents need, 390.0473 and 540.2835 by then. On the console, with one "Alpha" button, 569.7638 and 569.7638 (#4768) |
| `Height = 2000` | no error. It reads 630: the bar sizes itself. 660 on the console (#4768) |
| `Style = 1` at run time, with one "Alpha" button (#4768) | no error. Height 570 in session 0 and 600, 40 px, on the console: 2 px more than the buttons, for this top-aligned bar, with the buttons' Top 0. With `Align = 0` the bar is the buttons' height exactly, as #2373 records (the Align table above) |
| `Wrappable = False`, `BorderStyle = 1` | no error. Height stays 630 |

### Events

Real clicks on the console, in the order each fired:

| Action | Events |
|---|---|
| Click on a button | MouseDown (button 1), MouseUp, Click, **ButtonClick** |
| Double-click on it | MouseDown, MouseUp, Click, ButtonClick, **ButtonClick**: no DblClick, and the second press raises only ButtonClick |
| Click on a pressed check button, then again | each: MouseDown, MouseUp, Click, ButtonClick, with Value already the new one, 0 and then 1 |
| Click on a group button that isn't pressed | MouseDown, MouseUp, Click, ButtonClick with Value 1 |
| Click on the group button that is pressed | MouseDown, MouseUp, Click: **no ButtonClick** |
| Click on a separator, a placeholder, a disabled button or the bar past the buttons | MouseDown, MouseUp, Click: no ButtonClick |
| Right-click on a button | MouseDown (button 2), MouseUp, Click: no ButtonClick |
| Click on a dropdown's face | MouseDown, MouseUp, Click, ButtonClick |
| Click on a dropdown's arrow | MouseDown, **ButtonDropDown**, and its menu opens. No MouseUp, Click or ButtonClick |
| Click on a menu item, or Down and Enter | **ButtonMenuClick** alone, with the ButtonMenu's Parent its button |
| A click away from the open menu | nothing |

- **ButtonClick comes after Click,** where the StatusBar's PanelClick comes before MouseUp.
- **A menu item that isn't Visible isn't shown.** The menu listed only "First".
- MouseDown's x and y are twips from the bar's top-left.
- Change didn't fire: it needs the Customize dialog, which wasn't opened.

### The files

VB6's save of the hand-written form, with the order it put each line in:

```
   Begin MSComctlLib.Toolbar Toolbar1 
      Align           =   1  'Align Top
      Height          =   660
      ...
      _ExtentX        =   10583
      _ExtentY        =   1164
      ButtonWidth     =   1005
      ButtonHeight    =   1005
      Appearance      =   1
      ImageList       =   "ImageList1"
      _Version        =   393216
      BeginProperty Buttons {66833FE8-8583-11D1-B16A-00C0F0283628} 
         NumButtons      =   9
         BeginProperty Button1 {66833FEA-8583-11D1-B16A-00C0F0283628} 
            Caption         =   "New"
            Key             =   "new"
            Description     =   "Makes one"
            Object.ToolTipText     =   "New file"
            Object.Tag             =   "t1"
            ImageIndex      =   1
         EndProperty
         BeginProperty Button2 {66833FEA-8583-11D1-B16A-00C0F0283628} 
            Key             =   "bold"
            ImageIndex      =   2
            Style           =   1
            Value           =   1
         EndProperty
         ...
         BeginProperty Button6 {66833FEA-8583-11D1-B16A-00C0F0283628} 
            Key             =   "ph"
            Style           =   4
            Object.Width           =   1500
         EndProperty
         BeginProperty Button7 {66833FEA-8583-11D1-B16A-00C0F0283628} 
            Caption         =   "Menu"
            Key             =   "drop"
            ImageIndex      =   3
            Style           =   5
            BeginProperty ButtonMenus {66833FEC-8583-11D1-B16A-00C0F0283628} 
               NumButtonMenus  =   2
               BeginProperty ButtonMenu1 {66833FEE-8583-11D1-B16A-00C0F0283628} 
                  Key             =   "m1"
                  Text            =   "First"
               EndProperty
               BeginProperty ButtonMenu2 {66833FEE-8583-11D1-B16A-00C0F0283628} 
                  Enabled         =   0   'False
                  Object.Visible         =   0   'False
                  Key             =   "m2"
                  Object.Tag             =   "mt"
                  Text            =   "Second"
               EndProperty
            EndProperty
         EndProperty
         BeginProperty Button8 {66833FEA-8583-11D1-B16A-00C0F0283628} 
            Enabled         =   0   'False
            Caption         =   "Off"
            MixedState      =   -1  'True
         EndProperty
         BeginProperty Button9 {66833FEA-8583-11D1-B16A-00C0F0283628} 
            Object.Visible         =   0   'False
            Caption         =   "Hidden"
         EndProperty
      EndProperty
   End
   Begin MSComctlLib.Toolbar Toolbar2 
      ...
      ButtonWidth     =   609
      ButtonHeight    =   1005
      ToolTips        =   0   'False
      AllowCustomize  =   0   'False
      Wrappable       =   0   'False
      Appearance      =   1
      HelpContextID   =   7
      Style           =   1
      TextAlignment   =   1
      _Version        =   393216
      BorderStyle     =   1
   End
```

- **ShowTips is written as `ToolTips`.**
  - The hand-written `ShowTips = 0 'False` was ignored without a message: the form ran with ShowTips True, and VB6's
    save dropped the line.
  - Set to False in the Properties window, it was saved as `ToolTips = 0 'False`, after ButtonHeight.
  - A control's property bag ignores a name the control doesn't read, so a wrong name costs the value and gives no
    error.
- **BorderStyle is written after `_Version`**, the one property that is.
- **The ImageList is bound by name,** `ImageList = "ImageList1"`, as VB6's own Web Browser form template has it.
- **ButtonWidth and ButtonHeight are HIMETRIC.** The designer rewrote ButtonWidth 609 as 1005 to fit the first
  Toolbar's images and captions. The second Toolbar, with captions to the right and no buttons, was saved 600 high
  rather than 660, at Top 3900.
- **A placeholder's `Object.Width` is twips.** 1500 ran as Width 1500. A StatusBar panel's `Object.Width` is
  HIMETRIC.
- **A button's Image is written as `ImageIndex`,** its position in the ImageList. At run time Image reads that Integer.
  Whether a design-time Image given by key is written as a key wasn't tried.
- **A button's lines, in the order VB6 wrote them:** Enabled, `Object.Visible`, Caption, Key, Description,
  `Object.ToolTipText`, `Object.Tag`, ImageIndex, Style, Value, `Object.Width`.
  - MixedState came after Caption. No button held every property, so MixedState's place against Key and the rest isn't
    pinned.
  - A button's ButtonMenus group comes after its own lines.
- **A ButtonMenu's lines:** Enabled, `Object.Visible`, Key, `Object.Tag`, Text.
- **The groups are named by their coclasses' GUIDs,** read from the type library: Buttons `{66833FE8-…}`, Button
  `{66833FEA-…}`, ButtonMenus `{66833FEC-…}` and ButtonMenu `{66833FEE-…}`, each `-8583-11D1-B16A-00C0F0283628`.
- **Run, the save gave every property back as written,** ShowTips aside. The Toolbar1 buttons' Images were 1, 2 and 3,
  as Integers. An invisible ButtonMenu read Visible False.
- **Double-clicked from the toolbox,** a Toolbar is written with Align 1, Height 660, Top 0, Width 6000, extents 10583
  by 1164, ButtonWidth 609, ButtonHeight 1005 and Appearance 1. Appearance is written even at its default.

### Caption widths (2026-10-27)

**The probe:**
- **The form:** twenty Toolbars from hand-written blocks with `Align = 0 'None`, 8000 twips wide, in a shown form.
- **The cases:** buttons were added from code, and ButtonWidth, ButtonHeight and each button's size read back in
  pixels.
- **The comparison:** each caption was also measured with the form's TextWidth in three candidate fonts. The Toolbar has
  no Font property.
- **The setting:** Windows 10 at 96 dpi, without visual styles. Native and p-code logged the same.

**The rule, for captions below the images:** a button is **the caption's width in Segoe UI 9 plus 7 pixels, and at
least 23**.

| Caption | Text width: MS Sans Serif 8 / Tahoma 8 / **Segoe UI 9** | Button width |
|---|---|---|
| `""`, `A`, `i`, `W`, `OK`, `Ab` | up to 16 in Segoe UI | **23**, the minimum |
| `File` | 16 / 16 / **18** | **25** |
| `Alpha` | 27 / 27 / **31** | **38** |
| `Save As` | 40 / 39 / **40** | **47** |
| `Alphabet` | 42 / 43 / **48** | **55** |
| `iiiiiiii` | 16 / 16 / **24** | **31** |
| `MMMMMMMM` | 72 / 64 / **88** | **95** |
| `A much longer caption here` | 130 / 131 / **148** | **155** |

**Segoe UI 9 fits every row exactly, and neither 8-point font fits any two.** MMMMMMMM would need 23 pixels of padding
in MS Sans Serif and 31 in Tahoma, where `Alpha` needs 11.

**This reconciles the 510.2362 above.** The first probes in this entry ran in session 0, not on a logged-on desktop.
There `Alpha` made a button 34 pixels wide, which is its 27 pixels in an 8-point font plus the same 7. So the caption
font is the system's: Segoe UI 9 on the Windows 10 desktop, an 8-point font in session 0. **That is inferred from the
fit,** not measured again in session 0. A reader on another
configuration should measure the caption in the system's font, not in a fixed one.

**With TextAlignment 1, captions to the right:** a button is **the caption's width in Segoe UI 9 plus 27 pixels, and at
least 43**. That held the same with an image bound and shown and with none.

| Caption | Segoe UI 9 | Button width |
|---|---|---|
| `""`, `i`, `A`, `OK` | up to 16 | **43**, the minimum |
| `Alpha` | 31 | **58** |
| `Save As` | 40 | **67** |
| `Alphabet` | 48 | **75** |
| `MMMMMMMM` | 88 | **115** |
| `A much longer caption here` | 148 | **175** |

**Heights:**
- **A bar with any caption** has buttons 38 high, or 22 with TextAlignment 1.
- **A bar with no caption at all** has buttons 22 high, image or no image.
- An image alone gives 23 × 22.
- The bar is the buttons' height plus 4 for Style 0, and their height for Style 1, flat.

**Every button on a bar has the widest button's width.** Mixed captions `A`, `Alphabet`, `""` and `OK` gave four
buttons of 55 each, at Left 0, 55, 110 and 165, or four of 75 with TextAlignment 1. With images, `A`, `Alpha` and
`MMMMMMMM` gave three of 95.

**The width follows the captions as they change:**
- `A` gave 23. `Caption = "Alphabet"` gave 55, and `Caption = "A"` again gave 23.
- Adding an `Alphabet` button widened both buttons to 55. Removing it narrowed the first back to 23.
- **After `Buttons.Clear`, ButtonWidth and ButtonHeight keep their last values,** 23 and 38, and so does the bar's
  height. A button with no caption added then brought the height down to 22.

**Captions with special characters:**
- **`&File` drew as "File" with the F underlined, but was measured with the ampersand,** at 35 rather than `File`'s 25.
  That fits the rule: `&File` is 28 pixels in Segoe UI 9.
- **A tab and a line break drew as nothing,** "Tabx" and "Twolines", on one line.
- **Neither fits the rule through the form's TextWidth.** TextWidth expands a tab to a tab stop and measures a broken
  caption by its widest line, so `Tab` vbTab `x` read 54 and `Two` vbCrLf `lines` 24, where the buttons were 40 and 62.
- **Measured against the same captions with the characters left out:**

  | Caption | Segoe UI 9 | Button |
  |---|---|---|
  | `Tabx` | 24 | 32 |
  | `Tab` vbTab `x` | | **40**: 8 more |
  | `Twolines` | 45 | 53 |
  | `Two` vbCrLf `lines` | | **62**: 9 more |
  | `Two` vbLf `lines` | | **61**: 8 more |
  | `Two` vbCr `lines` | | **54**: 1 more |

  **So the bar measures a caption on one line, with each control character taking a width of its own:** about 8
  pixels for a tab or a line feed, and 1 for a carriage return. That is measured, not explained.
- **`Tabx` and `Twolines` came out one pixel above the rule,** 32 and 53 where 31 and 52 were expected. The eight
  captions in the first table fit it exactly. Rounding in the TextWidth comparison may account for it. An
  implementation that measures with the system font itself, rather than through TextWidth, should land within a pixel.

**Styles, on a flat bar, with the caption `Alpha`:**
- default and check: 38;
- **dropdown: 53**, the button and a 15-pixel arrow;
- separator: 8.

**A bar narrower than its buttons:**
- **Wrappable True, the default:** six 55-pixel buttons on a 133-pixel bar went into **three rows of two**. Their Tops
  were 2, 40 and 78, and the bar's Height grew to 118, three rows of 38 plus 4.
- **Wrappable False:** the same six went back into one row, at Left 0 to 275, past the bar's right edge. They kept
  Visible True. The bar's Height went back to 42.
- With Wrappable False from the start, Width 2000 or 1000 left the six in one row. Wrappable True with Width 8000 gave
  one row again.

### A tab in a caption, in session 0's font (2026-12-14, #6936, SP6)

**The question.** The rows above found that a tab added 8 pixels on the logged-on desktop, where the caption font is
Segoe UI 9. #6886 found that a tab's extent from `GetTextExtentPoint32W` is unreliable in a 32-bit process: in 5 of 7
processes it was 0 pixels, and in the others the width of the glyph the tab maps to. Does a tab add a fixed 8 pixels,
or the width of its glyph in the caption font?

**The probe.** One Toolbar, `Align = 1`, on a shown form. For each caption, the buttons were cleared, one button was
added with that caption, and ButtonWidth and ButtonHeight were read in twips. Then TextAlignment was set to 1 and the
captions were run again. Run from PowerShell Direct, so in session 0, where the caption font is an 8-point font (see
*Caption widths* above). `Screen.TwipsPerPixelX` was 15. Built with `/make` on vb6.exe 6.00.9782 with MSVBVM60
6.00.9848, en-GB, with MSCOMCTL.OCX, as native code and as p-code: both logged every row the same.

| Caption | ButtonWidth, captions below | Pixels | ButtonWidth, captions right (TextAlignment 1) | Pixels |
|---|---|---|---|---|
| `AB` | 345.2599 | 23, the minimum | 645.1654 | 43, the minimum |
| `A` vbTab `B` | 360 | **24** | 659.9055 | **44** |
| `A B`, a space | 360 | **24** | 659.9055 | **44** |
| `A` vbTab vbTab `B` | 404.7874 | **27** | 705.2599 | **47** |
| vbTab, `A` vbTab, vbTab `A`, `""` | 345.2599 | 23 | 645.1654 | 43 |
| `WWWWWWWW` vbTab `W` | 1635.024 | 109 | 1934.929 | 129 |

ButtonHeight was 540.2835 with a caption below and 329.9528 otherwise. Assigning `A` vbTab `B` to the Caption of a
button added as `AB` gave 360, as adding it did. Each Caption read back with its tabs.

**What it shows.** In session 0's 8-point font a tab added 3 pixels, the same as a space: `A` vbTab `B` was 24
pixels, as `A B` was, and two tabs added 6. That is the width #6886 found for the glyph a tab maps to in MS Sans Serif
8.25, so these rows fit a tab measured as its glyph, and not the fixed 8 pixels the desktop rows gave. The desktop's 8
would then be the glyph's width in Segoe UI 9.

**The glyphs, measured with GDI on the host** (Windows Server 2025, 96 dpi, 2026-12-14, not the oracle VM). Each font
was created at its point size, the tab mapped to a glyph with `GetGlyphIndicesW`, and that glyph measured with
`GetTextExtentPointI`. 32-bit and 64-bit processes gave the same widths:

| Font | The tab's glyph | A space | `AB` |
|---|---|---|---|
| Segoe UI 9 | **8** | 3 | 15 |
| MS Sans Serif 8 and 8.25 | **3** | 3 | 14 |
| Tahoma 8 and 8.25 | 11 | 3 | 13 |
| Arial 9.75 | 10 | 4 | 18 |

Segoe UI 9's 8 is the desktop rows' 8. In MS Sans Serif 8 a tab and a space are both 3, as in the rows above, and `AB`
is 14, so `AB` is 21 pixels and takes the minimum. Tahoma 8 would have made `A` vbTab `B` 31. So session 0's caption
font fits MS Sans Serif 8, which is inferred from these widths: its name wasn't read.

**Not measured:** a line break in this font, and a tab with an ampersand.

### Drawing a bound ImageList (2026-10-27, #2334)

**The probe:**
- **The form:** eight Toolbars from hand-written blocks with `Align = 0 'None`, stacked down a shown form, and six
  ImageLists filled at run time.
- **The images:** each is a solid colour with a black one-pixel border and a square of the mask colour, `&HC0C0C0`,
  in its top-left corner, a quarter of its width. The corner shows where an image sits and whether it was masked.

  | List | Images |
  |---|---|
  | IL16 | red, yellow, cyan, 16 × 16 |
  | IL32 | the same at 32 × 32 |
  | ILHot | green, dark green: **no third image** |
  | ILDis | blue, navy: **no third image** |
  | ILEmpty | none |
  | ILNoMask | as IL16, filled after `UseMaskColor = False` |

- **The buttons:** each bar got four, from Add: "One" with image 1, no caption with image 2, "Three" with image 3, and
  "Four" with no image.
- **The measurements:** sizes from code, and screenshots at 96 dpi, without visual styles. A driver on the guest's
  console moved the mouse. Native and p-code logged and drew the same.

**Button size follows the image size and TextAlignment:**

| Bar | ButtonWidth × ButtonHeight | In pixels | Bar Height |
|---|---|---|---|
| no buttons, no list | 360.0005 × 329.9533 | 24 × 22 | 600, as written |
| IL16, captions below | **540.2835 × 569.7638** | **36 × 38** | 630 |
| **no list, the same captions** | **540.2835 × 569.7638** | **36 × 38** | 630 |
| IL16, **TextAlignment 1**, captions right | **840.189 × 329.9528** | **56 × 22** | 390 |
| **IL32**, captions below | **585.0709 × 810.1418** | **39 × 54** | 870 |
| IL16, Style 1, flat | 540.2835 × 569.7638 | 36 × 38 | **570**, the buttons at Top 0 rather than 30 |

- Every button on a bar has the bar's size, with or without its own caption or image.
- **A bar with captions and no list is already sized for a 16 × 16 image.** Binding IL16 to it afterwards changed nothing,
  and setting its buttons' images then drew them in the space it had.

**Where the image sits,** measured from the button's top-left corner, the border included:

| Bar | Button | Image | Caption |
|---|---|---|---|
| IL16, captions below | 36 × 38 | 16 × 16 at **10, 3**: centred across, 3 down | below it, its text 23 to 31 down |
| IL16, TextAlignment 1 | 56 × 22 | 16 × 16 at **5, 3** | to its right. "One"'s text ran from 34 to 51 across, ending 4 pixels from the right edge |
| IL32, captions below | 39 × 54 | 32 × 32 at **3, 3** | below it, its text 39 to 47 down |

- **A button with no image keeps the image's space.** "Four" drew its caption where the others did, below or to the
  right of an empty square.
- The button's raised edge is two pixels: white and 227 at the top and left, 160 and 105 at the bottom and right.

**UseMaskColor:**
- **With UseMaskColor True,** the corner drew in the button face, 240: **masked**.
- **ILNoMask, filled with UseMaskColor False,** drew the corner in 192: **not masked**.
- **`IL16.UseMaskColor = False` after binding** unmasked every bar bound to IL16 at its next paint. TA was refreshed, but
  the corner showed 192 on the other bars too. IL32's bar stayed masked.
- **`ILNoMask.UseMaskColor = True` after binding** wasn't read. The resized bar above it covered that bar by then.

**HotImageList and DisabledImageList:**

| Button | Standard bar, Style 0 | Flat bar, Style 1 |
|---|---|---|
| 1, enabled, image 1 | red, **unchanged under the mouse** | red; **under the mouse, green: ILHot's image 1**, with a raised edge |
| 2, disabled, image 2 | **navy: ILDis's image 2** | navy, unchanged under the mouse |
| 3, disabled, image 3, which ILDis lacks | **no image**, and the caption embossed grey | the same |
| 4, enabled, image 3, which ILHot lacks | cyan, unchanged under the mouse | cyan; **under the mouse, no image at all**, with a raised edge |

So **only a flat bar draws hot images.** **A disabled button draws DisabledImageList's image, and a missing index in
either list draws nothing,** not the normal image.

**Binding and rebinding:**
- **`Set ImageList = ILEmpty`, an empty list, raises 35613,** "ImageList must be initialized before it can be used",
  and the bar stays unbound. A button's `Image = 1` then raises 35613 too.
- **Replacing a bound list,** `Set ImageList = IL32` on a bar bound to IL16 with images set, raised nothing.
  - **Every button's Image went to 0,** as unbinding does.
  - The buttons grew to 39 × 54 at once, before any image was set again.
  - Setting the images again drew IL32's.

### The Properties window

Thirty-two rows:
- (About), (Custom), (Name), Align, AllowCustomize, Appearance, BorderStyle, ButtonHeight, ButtonWidth, DragIcon,
  DragMode;
- Enabled, Height, HelpContextID, HelpFile, Index, Left, MouseIcon, MousePointer, Negotiate, OLEDropMode, ShowTips;
- Style, TabIndex, Tag, TextAlignment, ToolTipText, Top, Visible, WhatsThisHelpID, Width and Wrappable.

ImageList, DisabledImageList, HotImageList and the buttons aren't rows. They are set in the property pages, which
weren't opened.

### Caption widths (#2373)

Measured in #1088, issuecomment-6445245253 (corrected; d4593637e): vb6.exe SP6,
MSCOMCTL.OCX 6.01.9782, native and p-code matching, Windows 10 console at 96 dpi without visual styles.
The host message font was Segoe UI 9. Caption widths below are single-line text extents; `&` counts.
The rule is extent +7, minimum 23 px below, or +27, minimum 43 px right.

| Caption | Segoe UI 9 extent (px) | Button below (px) |
|---|---:|---:|
| File | 18 | 25 |
| Alpha | 31 | 38 |
| Save As | 40 | 47 |
| Alphabet | 48 | 55 |
| iiiiiiii | 24 | 31 |
| MMMMMMMM | 88 | 95 |
| A much longer caption here | 148 | 155 |
| &File | 28 | 35 |
| Tabx | 24 | 32 |
| Twolines | 45 | 53 |

The last two exceed +7 by one pixel, unexplained. Do not special-case them to conceal that.
Tabs and LF add 8 px each; CR adds 1 px. None draws: Tab-tab-x measured 40 px,
Two-CRLF-lines 62, Two-LF-lines 61, Two-CR-lines 54. TextWidth's tab stops and
multiline measurement do not describe these captions. `&File` displays File with the F underlined.
The earlier Alpha dimensions came from session 0; the system-font explanation for that difference is inferred.

All buttons share the widest caption width, recomputed after edits/add/remove. Clear retains the last
ButtonWidth, ButtonHeight and bar height. Any caption gives 38 px button height below, otherwise 22 px;
right alignment gives 22 px. Style 0 adds 4 px to the bar height and starts buttons at 2 px;
flat Style 1 starts at 0 and adds nothing. Flat Alpha dropdowns measured 53 px (38 +15), separators 8 px.
Six 55 px buttons on a 133 px bar wrapped into three rows of two, at Tops 2/40/78 and bar height 118.
Wrappable False kept one row extending past the right edge, all Visible True, bar height 42.

### Windows caption metric follow-up (#2334, supervisor measurement, 2026-10-28)

GDI was measured on Windows with WinForms TextRenderer, Segoe UI 9 pt at 96 dpi,
without padding. Whole-string and summed-character extents were:

| Caption | Whole string (px) | Sum of characters (px) |
|---|---:|---:|
| OK | 16 | 16 |
| iiiiiiii | 24 | 24 |
| Save As | 40 | 40 |
| MMMMMMMM | 88 | 88 |
| Alphabet | 48 | 48 |
| A much longer caption here | 148 | 148 |
| Twolines | 46 | 47 |

Whole-string GDI extents match the measured button widths. This supersedes the
per-glyph rounding model: Skia's rounded advances give 147 for the long caption,
and character sums also miss Twolines. The earlier TextWidth figure of 45 for
Twolines remains recorded above; the whole-string extent of 46 accounts for its
53 px button without a caption-specific correction. Windows uses GetTextExtentPoint32W
with a font at its 96 dpi pixel height; other hosts retain per-glyph rounding.

The console widths above used Windows 10 19044's Segoe UI (`segoeui.ttf`, 955,804 bytes,
SHA-256 `ba32a222b23d727267cf1aba4e5296fe84ce99b9d910915103fc085d7931bc88`).
The supervisor repeated GetTextExtentPoint32W with Segoe UI, height -12 and default quality
on that VM and on Server 2025 build 26100 (2026-10-28):

| Caption | Oracle VM (px) | Server 2025 (px) |
|---|---:|---:|
| Tabx | 25 | 25 |
| Twolines | 46 | 47 |
| OK | 16 | 16 |
| MMMMMMMM | 88 | 88 |
| A much longer caption here | 148 | 148 |

Server 2025's font was 959,752 bytes, SHA-256 prefix `8134DBCD09E7B123…`.
The installed font build changes the metrics: Twolines therefore gives a 54 px button
there, versus the oracle's 53 px. Exact console expectations apply only to the oracle
font digest; Windows sizing follows the installed font's GDI extent on other builds.

### In HexIDE

The runtime-only portions of #1088 model a top-level MSComctlLib.Toolbar's scalar defaults and measured
assignments, including no-effect size writes, and its Buttons/ButtonMenus collections and item scalar
properties. #2373 measures captions on one line in the host font, using the later console measurement's
padding/minima, shared widths, caption-driven height, Clear retention and wrapping/overflow rules.
Tabs/LF/CR add their measured widths and do not draw; ampersands contribute to width and mark mnemonics.
The ten oracle extents are pinned, including the two one-pixel discrepancies, without caption-specific fixes.
Non-default-style item Top/Height remain refused. Hidden Left/Top
refuse rather than reproduce build-dependent junk; hidden Width/Height remain zero. Unmeasured conversions
refuse. The designer still carries every Toolbar block verbatim. Nested and control-array bars retain the load
refusal. Designed top-level bars now load their Buttons and ButtonMenus property bags, including the measured Object.* aliases, numeric ImageIndex values, ToolTips and
twips placeholder widths. Saved HIMETRIC button dimensions are not applied as runtime size assignments;
runtime geometry still uses only the measured content cases. Runtime drawing and the measured pointer/dropdown
menu events are implemented;
#2334 adds the runtime ImageList binding slice: populated-list binding, index/key Image validation (including
Buttons.Add), unbinding/reset and the bound-list Remove/Clear lock. HotImageList and DisabledImageList read
the measured Nothing defaults; populated-list assignments now support the measured drawing probe. Empty-list binding raises 35613; replacing a bound list resets every Image
to Integer 0 and recomputes geometry immediately, releasing the old list's shrink lock. The [#4147 measurements](https://github.com/hexide-io/HexIDE/issues/4147) add numeric CInt/Empty selectors, case-sensitive keys and the measured selector errors. Boolean False selectors remain refused: #4147 measured True only. Saved top-level bars now resolve their
named populated ImageList after controls are created, including when the list follows the bar in the file,
retaining saved Integer selectors and preserving both files byte for byte. Missing, ambiguous and wrong-type
saved references refuse rather than guess an unmeasured result. The later #2334 drawing measurement supplies
16 px captioned buttons at 38 px high below or 22 px right, and 32 px captioned buttons at 54 px high below
with a 39 px minimum width; caption widths retain #2373's rule. Other populated image geometries refuse
pending measurements. Image painting now follows #2334’s recorded offsets and paint-time UseMaskColor; populated alternate lists supply disabled images and flat-only hot images by position, and missing alternate indexes draw nothing. [#4147](https://github.com/hexide-io/HexIDE/issues/4147) adds alternate-list clearing, shorter populated lists and the measured assignment errors (13 for Strings, 380 for empty lists, 35610 for PictureBox). HexIDE deliberately preserves the previous list after refusing PictureBox, rather than reproducing VB6’s clear-on-error side effect: under the Fidelity Principle a refused assignment should leave its target intact. Other alternate geometries and hot/disabled rendering without an alternate list remain unmeasured. No new VB6 measurements were made. Part C verifies the existing verbatim preservation path against the saved
Toolbar form and ImageList companion byte for byte, both unchanged and after a form-caption edit, and through a
second save. This preserves `ToolTips`, BorderStyle after `_Version`, HIMETRIC button dimensions, twips placeholder
widths and the nested ButtonMenus without modelling or rewriting them. The runtime loading slice does not yet
enable editing/rewriting Toolbar property bags in the designer. No new VB6 measurements were made for these portions.

### A button's Image from other types, keys by case, and the Hot and Disabled lists (2026-11-16, #4147)

vb6.exe SP6, `/make`, native and p-code agreeing in every row. **The setup:** a form with an MSCOMCTL `Toolbar1` and four ImageLists, and a 16-pixel PictureBox to paint squares into them at run time.
- `ImageList1` holds 3 images, keys `Img1` to `Img3`, and is bound as `Toolbar1.ImageList`. One button was added with Image 1.
- `ImageList2` holds 3 images, `ImageList3` holds 1, and `ImageList4` is empty.

Each row set `Buttons(1).Image` to 1 first, then to the value under `On Error Resume Next`, and read it back.

#### A button's Image

| Set to | Error | Image afterwards |
|---|---|---|
| `2#`, `CSng(2)`, `CByte(2)`, `CCur(2)`, `CDec(2)` | | Integer 2 |
| `1.6#` | | Integer 2 |
| `2.5#` | | Integer **2**: half to even, as CInt |
| `3E0` | | Integer 3 |
| `0` | | Integer 0 |
| `Empty` | | Integer 0 |
| `True` (-1), `-1` | 35600 | Integer 1, unchanged |
| `4`, past the 3 images | 35600 | Integer 1 |
| `Null` | 35603 | Integer 1 |
| `""` | 35603 | Integer 1 |
| `"Img2"` | | String `Img2` |
| `"IMG2"`, `"img2"` | **35601** | Integer 1: **keys are case-sensitive** |
| `"Nope"` | 35601 | Integer 1 |
| `"2"` | 35601 | Integer 1: a String is always a key, never an index |

`Buttons.Add`'s Image argument follows the same rules: `2#` gives Integer 2, `"IMG3"` is 35601, `-1` is 35600 and `""` is 35603.

#### HotImageList and DisabledImageList

Each step follows the one before it, with Hot and Disabled behaving alike:

| Step | Error | The list afterwards |
|---|---|---|
| `Set … = ImageList2` (Hot) or `ImageList3` (Disabled, 1 image against the bound list's 3) | | that list |
| `… = "x"` | 13 | unchanged |
| `Set … = ImageList4`, empty | **380** | unchanged |
| `Set … = Picture1`, a PictureBox | **35610** | **Nothing**: the failed assignment clears it |
| `Set … = Nothing` | | Nothing |

- **A list with fewer images than the bound ImageList is accepted** (`ImageList3`, 1 against 3).
- **An empty list raises 380 here.** That differs from the bound ImageList, where #2334 measured 35613.
- **A PictureBox raises 35610 and clears the list.** That's an error that also changes state.
- **The button's Image is untouched** by any of these.
- **What resisted a rule:** none. The one surprise is the PictureBox row, which both raises and clears.
- **Not measured:** how a Hot or Disabled list with fewer images draws a button whose image it lacks.

### List bindings by value type, alternate-list geometry, a button's Image by type, and saved references (2026-11-21, #4407, SP6)

**The question.** #4407 collected the image cases #4147 left refused:
- a saved ImageList reference that's missing, ambiguous or of the wrong type;
- binding value types not yet measured;
- alternate lists whose geometry isn't the measured 16 px.

**The probe.** It used the corpus's saved Toolbar form (`corpus/inbox-controls/saved/toolbar/`), whose `Toolbar1` is saved bound to `ImageList1`, a 16 × 16 list of three images. Added to it were an empty `ImageList2` and a `TextBox`. At run time, `ImageList2` was given 32 × 32 and two images from `Form1.Icon`.

Before each binding row, the bar was reset: `ImageList1` bound, both alternate lists `Nothing`, and button 1's `Image` set to 1. Each binding went through `Dim t As Object` to reach its run-time answer. The early-bound forms ran in projects of their own, since some don't compile. Built with `/make` on vb6.exe SP6 with MSCOMCTL.OCX, as native code and as p-code, every project logged the same lines both ways. A second project started each Let and Variant row from an unbound bar, set the bound list again, bound each alternate list before refusing it, and tried halves for Image.

**Binding the lists, late-bound:**

| Assigned | `ImageList` | `HotImageList`, `DisabledImageList` |
|---|---|---|
| `Set t.X = Text1`, `= Toolbar2`, `= New Collection` | **35610**, and ImageList becomes **Nothing**; button 1's Image stays 1 | **35610**; the list stays Nothing |
| `t.X = 5`, `= Empty`, `= Null` | **13**; the list is unchanged | **13** |
| `t.X = ImageList1`, a Let of the list | no error: from unbound, it binds as a Set does | no error: bound |
| `Set t.X = v`, `v` a Variant holding ImageList1 | from unbound, bound | bound |
| `Set t.X = ImageList1`, the list already bound | no error; button 1's Image **stays 1** | not run |
| `Set t.X = ImageList2`, the 32 px list | bound; button 1's Image becomes 0 | **380**; the list stays Nothing |
| `Set t.X = Nothing` | unbound; button 1's Image becomes 0 | unbound |

**Mixed geometry, the other way round:** with ImageList2 (32 px) bound as the ImageList, `Set HotImageList = ImageList1` (16 px) raised **380** too. So an alternate list has to match the bound list's size, either way round.

**Refusing an alternate list that's already bound:** with HotImageList or DisabledImageList bound to ImageList1, `Set` to `Text1` raised 35610 and **cleared it to Nothing**, as ImageList is cleared. `= 5` (13) and `Set` to the 32 px list (380) left it bound to ImageList1.

**Early-bound:**
- `Toolbar1.ImageList = 5` and `Toolbar1.HotImageList = 5` are **compile errors**, "Type mismatch".
- `Toolbar1.ImageList = Empty` and `= Null` compile, and raise **424**, not the 13 they raise late-bound.
- `Toolbar1.ImageList = ImageList1`, a Let, binds from unbound.

**A button's `Image`, by the type assigned** (ImageList1 bound, 3 images):

| Assigned | Err | Image reads |
|---|---|---|
| `False` | 0 | 0 |
| `True` | **35600** | 1, unchanged |
| `#1/2/1900#`, a Date of 3 | 0 | 3 |
| `2@`, `2!`, `CByte(2)`, `CDec(2)` | 0 | 2 |
| `0.5`, `1.5`, `2.5`, `2.6`, `3.4` | 0 | 0, 2, 2, 3, 3: halves go to even |
| `CSng(2.5)`, `CCur(2.5)` | 0 | 2 |
| `"2"` | **35601**: a String is a key, even when it looks like a number | 1 |
| `Empty` | 0 | 0 |

Image always read back as an Integer. Early-bound, `Image = False` gave the same as late-bound.

**A saved reference that doesn't resolve loads without an error, and reading it raises 430.** Each case edited only the bar's `ImageList = "ImageList1"` line:

| Saved | Loading | `Toolbar1.ImageList` | Button 1's Image |
|---|---|---|---|
| `"ImageList1"`, as saved | no error | ImageList1 | 1 |
| `"imagelist1"` | no error | ImageList1: the name's case doesn't matter | 1 |
| `"NoSuchList"` | no error | **430** "Class does not support Automation or does not support expected interface" | 1 |
| `"Text1"` | no error | **430** | 1 |
| `"Toolbar2"` | no error | **430** | 1 |
| `"ImageList1"`, with the list saved as a control array element (`Index = 0`) | no error | **430** | 1 |

The saved button images keep their indexes even when the list doesn't resolve.

**What it shows:**
- **A non-list object is 35610 for all three lists, and clears the list it was assigned to.** That's the PictureBox row above, now seen for every non-list object and for the alternate lists. A number, Empty or Null is 13 late-bound and leaves the list as it was.
- **A Let of a list binds,** late or early.
- **Setting the bound list again keeps every button's Image.** Binding a different list resets them to 0 (above).
- **A list of another size is refused as an alternate,** 380, and leaves the alternate as it was.
- **A button's Image takes any number,** rounded as `CInt` rounds, halves to even. True is -1 and raises 35600.

**Not measured:** drawing, which needs the console. The disabled and hot rendering with no alternate list is measured since, in *Drawing a disabled or hot button with no alternate list*, below. Mixed geometry is still open.

### Drawing a disabled or hot button with no alternate list (2026-11-22, #4407, console, SP6)

**The question.** The section above left drawing open. What does VB6 draw for a disabled button when no
`DisabledImageList` is bound, and for a hot button on a flat bar when no `HotImageList` is?

**The probe.** One `Sub Main` project, built with `/make` on vb6.exe SP6 with MSCOMCTL.OCX, as native code and as p-code,
and run on the guest's console. The two builds logged identical output, every line.
- **The form:** two Toolbars, `Toolbar1` with `Style` 0 (standard) and `Toolbar2` with `Style` 1 (flat). Both were bound
  at run time to one 16 × 16 ImageList, whose `MaskColor` was magenta, with `UseMaskColor` True. Both alternate lists read
  `Nothing`.
- **The images:** the program wrote two 24-bit bitmaps and added them with `LoadPicture`. Everything outside the shapes
  below is the mask colour.
  - **"stripes":** rows 2 to 13 hold one column of each colour: black, white, `F0F0F0`, `C0C0C0`, `808080`, `404040`,
    red, green, blue, yellow, cyan, `FEFEFE`, `E0E0E0` and `A0A0A0`.
  - **"square":** a black 6 × 6 square in the middle.
- **The buttons:** four on each bar. `a` and `c` are enabled, showing "stripes" and "square". `b` and `d` are the same,
  disabled.
- **The read:** the form was shown, and each button's pixels were copied from the screen with `BitBlt` and read with
  `GetPixel`. Then the cursor was moved over a button with `SetCursorPos`, and the button read again.
- **The guest's system colours:** button face `F0F0F0`, 3-D shadow `A0A0A0`, 3-D highlight `FFFFFF`.

**An enabled button** draws its image as it is, transparent where the mask colour is. On the 23 × 22 standard button
its top-left corner sat 3 pixels in from the button's left edge and 3 down from its top.

**A disabled button with no `DisabledImageList` draws its image embossed,** on both bars, at the enabled image's
position:
- **The shape** is every pixel that isn't transparent and isn't pure white. It's drawn in the 3-D shadow colour.
- **Under it,** the same shape is drawn in the 3-D highlight colour, one pixel right and one pixel down. Where the two
  overlap, the shadow shows.
- **Pure white is left out of both,** so the button face shows through there. Nothing else is: `FEFEFE`, `E0E0E0` and
  the face colour `F0F0F0` itself became shadow, as black did.

One row of "stripes", as drawn disabled:

| Source column | black | white | `F0F0F0` | every other colour, `FEFEFE` included |
|---|---|---|---|---|
| Drawn | shadow | nothing | shadow | shadow |
| One pixel right and down | highlight, where no shadow covers it | nothing | highlight, where no shadow covers it | the same |

"Square" came out as a 6 × 6 shadow square, with a highlight line one pixel wide down its right side and along its
bottom.

**A hot button on a flat bar with no `HotImageList` draws its normal image,** and gains a raised edge one pixel wide:
highlight along the top and left, shadow along the right and bottom.
- **Hovering `a` and then `c`** each changed 61 pixels, all of them on the edge. The image's pixels were identical hot and
  at rest.
- **Moving off `a`** put it back exactly as it was.
- **Hovering a standard bar's button** changed no pixel.
- **Hovering a disabled button on the flat bar** changed no pixel either: no edge, and the emboss stayed.

**Not told apart:** whether the colour left out of the emboss is white itself or the 3-D highlight colour, which are the
same on this guest.

**Not measured:**
- **Mixed geometry.** A run-time assignment of an alternate list of another size raises 380 (above), so only a saved
  form could reach it, and none was tried.
- **A disabled button's caption,** a pressed or checked button, and a button whose image list has `UseMaskColor` False.
- **Other system colours,** high contrast, and images with more than 24 bits or with alpha.

**In HexIDE,** on main at `d4c9b47c5`, `ToolbarImage.SelectedList`
(`IDE/HexIDE.Runtime/BuiltinControls/ToolbarImage.cs:25-32`) chooses `DisabledImageList` for a disabled button, and
`HotImageList` for a hot button on a flat bar. When that list is `Nothing` it chooses none, so `Render` (`:76`) draws no
image. VB6 draws the emboss and the normal image. #4407 tracks building it.

### List bindings through a Variant, and alternate lists by size and emptiness (2026-12-14, #4407, SP6)

**The question.** Two binding cases were left refused after the 11-21 rows. First, the early-bound Let of a number,
Empty or Null went through a Variant, where the rows above used a literal (a compile error) or the keywords. Second,
an alternate list's geometry was measured only at 16 px and against a 32 px list with images.

**The probe.** A form held `Toolbar1`, `Toolbar2` and six ImageLists. At run time `IL16` and `IL16b` were each given one
16 × 16 bitmap, `IL24` and `IL24b` one 24 × 24 bitmap, and `IL32e` was given `ImageWidth` and `ImageHeight` 32 with
no image. `ILe` was left empty at 0 × 0. Every row ran under `On Error Resume Next`. Built with `/make` on vb6.exe
6.00.9782 with MSVBVM60 6.00.9848, en-GB, with MSCOMCTL.OCX, as native code and as p-code: both logged every row the
same. The rows' descriptions came from a second run of A1, A2, A5 and A8.

**Binding a value that isn't a list.** Before each row, `Set Toolbar1.ImageList = IL16`. `Pick(i)` is a Function
returning a Variant.

| Row | Assignment | Err | `ImageList` afterwards |
|---|---|---|---|
| L1 | `Form1.Toolbar1.ImageList = Pick(i)`, holding 5, 0, Empty, Null, `"IL16b"`, 1.5 or True | **424** each | IL16, unchanged |
| L2 | `o.ImageList = Pick(i)`, `o` a `Dim o As Object` holding Toolbar1, the same seven | **13** each | IL16, unchanged |

So through a Variant the early-bound Let is 424 for every value, as it was for the `Empty` and `Null` keywords above.
A String naming a list doesn't bind it, early or late.

**Binding an alternate list.** Before each row all three lists were set to Nothing, and then the normal list was bound
where one is named.

| Row | Normal list | Assignment | Err | The alternate afterwards |
|---|---|---|---|---|
| A1, A2 | IL16 | `Set DisabledImageList = IL32e`, `Set HotImageList = IL32e` | **380** "ImageList Image sizes must be the same" | Nothing |
| A3, A4 | IL24 | `Set DisabledImageList = IL24b`, `Set HotImageList = IL24b` | 0 | IL24b |
| A5, A6 | none | `Set DisabledImageList = ILe`, `Set HotImageList = ILe` | **35613** "ImageList must be initialized before it can be used" | Nothing |
| A7 | none | `Set DisabledImageList = IL32e` | **35613** | Nothing |
| A8 | IL16 | `Set DisabledImageList = ILe` | **380** | Nothing |
| A9 | IL24 | `Set DisabledImageList = ILe` | **380** | Nothing |
| A10 | IL24 | `Set DisabledImageList = IL32e` | **380** | Nothing |

The normal list bound without an error in every row.

**What it shows:**
- **An empty alternate list is refused whatever size it was given:** 35613 with no normal list, and 380 with one.
- **Two lists of one size bind at 24 px as at 16.** With the 11-21 rows, a populated alternate list binds when its
  size matches the normal list's, and is 380 when it doesn't.

**Not measured:** a populated alternate list of a size other than 16 px with no normal list, and an empty list given
16 × 16 as an alternate to a 16 px list.

### Saved lists of different sizes, a reference by index, and a disabled caption (2026-12-25, #4407, `/make`, native and p-code, SP6)

**The questions.** What the sections above left: lists of two sizes in one saved bar, which a program can't bind; a saved name that fits two lists; alternate lists with no normal one; typed variables and an `As Control` receiver; and a disabled button's caption.

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB, 96 dpi, MSCOMCTL.OCX 6.01.9782. Each form was saved with
ImageLists of one image each: a red square on 16 by 16 pixels, a blue one on 16 by 16, and a green one on 32 by 32. Button 1 is enabled and button 2 disabled. The pixels were copied from the screen, at rest and with the cursor on a button. Native and p-code logged the same lines.

**Lists of different sizes, saved together, load with no error and are drawn at their own sizes:**

| Saved lists | Button size | What is drawn |
|---|---|---|
| normal 16, disabled 32 | 23 × 22 | the enabled button's as usual. The disabled button's green image starts at the usual corner and **runs on past the button's right and bottom edges**, down to the end of the bar |
| normal 32, disabled 16 | 39 × 38 | the disabled image at the button's usual corner, 3 pixels in and 3 down. It isn't centred |
| normal 16, hot 32, a flat bar | 23 × 22 | at rest as usual. Hot, the green image from the usual corner, cut off at the button's edge |
| no normal list, disabled 32 | 23 × 22 | **nothing on the enabled button.** The disabled one as in the first row |
| no normal list, hot 32, a flat bar | 23 × 22 | nothing at rest, and the hot image under the cursor, cut off the same way |

- **The normal list alone sets the button size.** With none it's 23 × 22, whatever size the others have. (discriminating: disabled 32 with normal 16; rules out the largest list)

**A saved name that fits two lists.** With `LA(0)` and `LA(1)` on the form, `ImageList = "LA(1)"` binds that element, and its image is drawn. `ImageList = "LA"` loads, reads as error 430 and draws nothing, as a missing name does. So a name with no index doesn't pick one.

**Binding at run time:**

| Assignment | Err |
|---|---|
| `Set tb.ImageList = il` and `tb.ImageList = il`, with `il As ImageList`: `tb` typed, `As Control`, or `As Object` | 0: bound |
| `Set c.ImageList = c`, with `c As Control` holding the Toolbar; `c.ImageList = 5` | 35610; 13 |
| `DisabledImageList` or `HotImageList` set to a filled list of 24 or 32 pixels, with no normal list | 0: bound |
| then `ImageList` set to one of 16 pixels; or `HotImageList` to one of another size than the disabled list | **380** |
| `ImageList` set to one of 32, with a 16 normal and a 16 hot list bound | **380**, and both stay |
| an empty list, 16 by 16, as the alternate of a filled 16 | 35613 |

- **All the lists that are bound must be of one size,** whichever came first, and the normal one is no exception. (discriminating: a 24 alternate, then a normal 16; rules out checking the alternates alone)

**A disabled button's caption is embossed,** as its image is, on a standard and on a flat bar: the text in the 3-D shadow colour, and the same one pixel right and one down in the highlight colour under it. It has no ClearType edges, though the enabled caption beside it has. With an image and a caption, both are embossed.

**A `ButtonHeight` too small for its captions, in a file written by hand:** a flat bar saved with 22 pixels read `ButtonHeight` 38, but drew its buttons 22 high, with no captions. Saved with 38, as VB6 saves it, it drew them. A standard bar drew them either way.

**Not measured:** a pressed or a checked button; an image list with `UseMaskColor` False; other system colours and high contrast.

### A Buttons bag in another order (2026-11-21, #21, design-time, IDE, SP6)

**The question.** #21's findings list asks, as Q15, whether the order of the lines inside an OCX's `BeginProperty` bag
matters to VB6. If it reads a bag by name, keeping a file's own order is courtesy. If it reads by position, it's
required.

**The probe.** VB6.EXE 6.00.9782 (SP6) in a clone of the oracle VM, started elevated and driven on its console. The
input was VB98's own `Template\Forms\Web Browser.frm` and its `.frx`. Its `tbToolBar` holds a `Buttons` bag with
`NumButtons = 6`, then `Button1` to `Button6`, each giving `Key`, `Object.ToolTipText` and `ImageIndex` in that order.
Two one-form projects were opened:
- **A,** the template as shipped;
- **B,** the same file with the bag rearranged three ways at once:
  - each button's three lines in reverse order;
  - `NumButtons` moved from first in the bag to last;
  - the `Button2` block placed before `Button1`, each keeping its own name.

Each project was opened, its designer shown, and VB6 closed. Each time VB6 asked to save the project and the form, as
it does for this template on Windows 10
([An OCX-bearing form, saved by HexIDE and opened by vb6.exe](serialization--file-format-fidelity.md#an-ocx-bearing-form-saved-by-hexide-and-opened-by-vb6exe-2026-11-21-160-sp6)),
and was answered Yes.

**What happened:**
- **Both loaded with no message and no log.** The designer drew the same six buttons in the same order, Back first.
- **The two saves were byte-identical:** `Web Browser.frm`, 8710 bytes each, and the `.frx` too.
- **So VB6 wrote B's bag in its own order,** `NumButtons` first, then `Button1` to `Button6`, each `Key`,
  `Object.ToolTipText`, `ImageIndex`. The file's order was gone.

So the Toolbar reads its `Buttons` bag by name, and a button by its `ButtonN` name, not by where its block sits. A writer
that changes the order inside this bag doesn't change what VB6 loads. The next VB6 save puts the order back anyway.

### Not measured

- **Another control's bag,** such as a ListView's `ColumnHeaders` or a StatusBar's `Panels`. This is one control.
- **A bag whose `NumButtons` disagrees with its blocks,** or one with a block missing.

### A button-less bar's height at load: its saved Height and its ButtonHeight (2026-12-15, #7191, `/make`, native and p-code, SP6)

**The question.** Two button-less bars aligned at the top have been measured, and each read a height equal both to its
saved `Height` and to its saved `ButtonHeight` plus 90 twips. The bar in [Defaults](#defaults) was 660 with
`ButtonHeight = 1005` HIMETRIC (570 twips), and the MDI form qf in
[A Toolbar or StatusBar alone on its edge](an-mdi-form-with-a-menu-and-aligned-pictureboxes.md#a-toolbar-or-statusbar-alone-on-its-edge-and-each-shown-again-beside-a-picturebox-2026-12-15-5313-7168)
had one at 420 with `582` (330 twips).
When the two disagree, which one sets the height?

**The probe.** qm, built as qf was: VB6 SP6 (VB6.EXE 6.00.9782), `/make`, native code and
p-code, each EXE run on the guest's console, Windows 10 at 96 dpi. Its MDI form has no menu and two MSCOMCTL Toolbars,
neither with buttons, each saved with `ButtonWidth = 609` and `Appearance = 1`:
- **Toolbar1,** `Align = 1`, saved `Height = 420` and `ButtonHeight = 1005` (570 twips);
- **Toolbar2,** `Align = 2`, saved at Top 2115, `Height = 900` and `ButtonHeight = 582` (330 twips).

`Sub Main` showed the MDI form, then after a `DoEvents` read each bar's place and size, its `ButtonHeight` and
`Buttons.Count`.

**Logged, native and p-code alike,** apart from the MDI form's place on the desktop:

| | Toolbar1 | Toolbar2 |
|---|---|---|
| Saved `Height`, and `ButtonHeight` + 90 | 420 and 660 | 900 and 420 |
| **`Height` read** | **660** | **900** |
| `Left`, `Top`, `Width` | 0, 0, 4560 | 0, 2115, 4560 |
| `ButtonHeight` | 569.7643 | 329.9533 |
| `Buttons.Count` | 0 | 0 |

The MDI form's Resize, during `Show`, gave `ScaleWidth` 4500 and `ScaleHeight` 1395, which is 3015 − 660 − 900 − 60.
Every `Err.Number` was 0.

**What the rows show.**
- **Neither saved value alone set the height.** Toolbar1 grew past its saved 420 to its `ButtonHeight` + 90.
  Toolbar2 kept its saved 900, above its `ButtonHeight` + 90.
- **The larger of the two fits all four bars:** these two, which tell the candidates apart, and the two earlier ones,
  where they were equal. That's a rule fitted to four bars, all of `Style` 0 and aligned at the top or bottom.
- **The MDI form's area lost each bar's height as read,** not as saved.
- **In pixels, at 96 dpi,** `ButtonHeight` read 37.98 pixels for Toolbar1 and 21.997 for Toolbar2 and qf's bar. Toolbar1's 660
  is 44 pixels and qf's 420 is 28: the button height rounded to whole pixels, plus 6. The 90 twips are those 6 pixels.

**Not measured:**
- a bar with buttons and a saved `Height` above their row;
- a flat (`Style = 1`) bar, an unaligned bar, or one aligned left or right. A bar changed to `Style = 1` at run time
  is measured in [What a bar paints beside its buttons, and its height by Style](#what-a-bar-paints-beside-its-buttons-and-its-height-by-style-2026-12-16-7205-make-native-and-p-code-sp6);
- a bar on an ordinary form whose two values disagree.

**HexIDE, on main at `6348dfd4d` (2026-12-15).** An MDI form with a Toolbar refuses before Initialize
(`IDE/HexIDE.Runtime/MdiFormLayout.cs:35-42`). On an ordinary form, a button-less bar's `Height` reads its last
height, 660 until it has buttons (`IDE/HexIDE.Runtime/BuiltinControls/VBToolbar.cs:428`, `:336-337`). The bar's own
height is set from that only once it has had buttons (`:233-237`), and the saved `ButtonHeight` isn't read
(`IDE/HexIDE.Runtime/Components/InBox/ToolbarComponentClass.cs:82-83`). No HexIDE test reads these two bars yet.

### What a bar paints beside its buttons, and its height by Style (2026-12-16, #7205, `/make`, native and p-code, SP6)

**The question.** On an MDI form, HexIDE shows the workspace's grey behind a Toolbar, because its bar draws no
background (#7205). What does VB6's bar paint where it has no button?

**The probe.** t1, built and run as qm was: VB6 SP6 (VB6.EXE 6.00.9782), `/make`, native code and p-code, each EXE run
on the guest's console, Windows 10 at 96 dpi. **Native and p-code logged the same lines.**
- **Two forms, each with one MSCOMCTL Toolbar,** saved as qf's was: `Align = 1`, `Height = 420`,
  `ButtonHeight = 582`, `Appearance = 1`, no buttons, `Style` 0.
  - **An MDI form,** with no menu and its default `BackColor`, AppWorkspace.
  - **An ordinary form,** with `BackColor = &H000000FF&`, red.
- **Each form was shown in turn, and its bar changed at run time in four steps,** each building on the one before:
  1. as loaded;
  2. `Style = 1`;
  3. three captioned buttons added, `Buttons.Add , , "One"` and so on;
  4. `Style = 0`.
- **After each step,** `Sub Main` refreshed the form and pumped messages for half a second. Then it read pixels with
  `GetPixel` three ways: from the form drawn by `PrintWindow` with flags 0, from the same with flag 2
  (`PW_RENDERFULLCONTENT`), and from the screen. **The three agreed at every point.**
- **The points,** taken from the bar's window rectangle:
  - 4 pixels in from its right end, 3 below its top, and again at its middle row;
  - 3 in from its left end, 3 above its bottom;
  - 20 right of its left end and 20 below its bottom, in the form's own area.

`GetSysColor` gave `COLOR_BTNFACE` as &HF0F0F0 and `COLOR_APPWORKSPACE` as &HABABAB. The colours below are COLORREF
hex, `&HBBGGRR`.

| Form, step | Bar, in pixels | Right end, top | Right end, middle | Left end, bottom | Below the bar |
|---|---|---|---|---|---|
| MDI, as loaded: `Style` 0, no buttons | 304 × 28 | F0F0F0 | F0F0F0 | F0F0F0 | ABABAB |
| MDI, `Style = 1` | 304 × 24 | F0F0F0 | F0F0F0 | F0F0F0 | ABABAB |
| MDI, three buttons, `Style` 1 | 304 × 40 | F0F0F0 | F0F0F0 | F0F0F0 | ABABAB |
| MDI, `Style = 0` | 304 × 44 | F0F0F0 | F0F0F0 | **696969** | ABABAB |
| red, as loaded | 304 × 28 | F0F0F0 | F0F0F0 | F0F0F0 | 0000FF |
| red, `Style = 1` | 304 × 24 | F0F0F0 | F0F0F0 | F0F0F0 | 0000FF |
| red, three buttons, `Style` 1 | 304 × 40 | F0F0F0 | F0F0F0 | F0F0F0 | 0000FF |
| red, `Style = 0` | 304 × 44 | F0F0F0 | F0F0F0 | **696969** | 0000FF |

**What the rows show:**
- **A bar paints the button face where it has no button,** whatever the form's colour, flat or not, and with
  buttons or without them. On the MDI form, the workspace's grey starts below the bar.
- **The 696969, a dark grey, came only with three `Style` 0 buttons,** where the point may fall on the first
  button's edge. Which part drew it wasn't measured.
- **The bar's height follows `Style`.** A button-less bar was 28 pixels high in `Style` 0 and 24 in `Style` 1, and one
  with three captioned buttons 44 and 40. `Style` 1 took 4 pixels less each time. [The bar](#the-bar) records 2 pixels
  over the buttons for a `Style` 1 top-aligned bar, and the height rows above 6 for `Style` 0, which fits.

**Not measured:**
- the colour between two buttons, or between a button and the bar's top edge;
- a bar saved with buttons, rather than changed at run time. One saved with `Style = 1` and no buttons is measured
  [below](#an-empty-bar-saved-with-style-1-and-style-changed-both-ways-2026-12-16-7233-make-native-and-p-code-sp6);
- a bar aligned elsewhere than the top, an unaligned bar, or `Appearance = 0`;
- another Windows colour scheme, where `COLOR_BTNFACE` differs.

**HexIDE, on main at `5b219d149` (2026-12-16).** `VBToolbar` sets its background transparent
(`IDE/HexIDE.Runtime/BuiltinControls/VBToolbar.cs:29`, and the styles at `:35` and `:41`), as #7205 reports.

### An empty bar saved with Style 1, and Style changed both ways (2026-12-16, #7233, `/make`, native and p-code, SP6)

**The question.** The section above changed `Style` only at run time, on a bar saved with `Style` 0. HexIDE keeps an
empty bar's height when its `Style` changes (#7233). So what height does a button-less bar read when it's saved with
`Style = 1`? And what does `Style = 0` give back, on a bar saved with either?

**The probe.** rg, built and run as t1 was. Native and p-code logged the same lines, and every `Err.Number` was 0.
- **Three forms, each with one top-aligned MSCOMCTL Toolbar.** Each bar was saved as t1's was: `Height = 420`,
  `ButtonHeight = 582`, `Appearance = 1`, and no buttons.
  - Form1, an ordinary form: saved `Style = 1`.
  - Form2, an ordinary form: saved `Style` 0.
  - An MDI form with no menu: saved `Style = 1`.
- **Each form was shown, then its bar's `Style` set twice.** After each step, `Sub Main` called `DoEvents`, then read
  the bar's `Height` and the form's `ScaleHeight`.

| Form, step | `Height` | Form's `ScaleHeight` |
|---|---|---|
| Form1, saved `Style = 1`, as loaded | **570** | 3015 |
| Form1, `Style = 0` | 420 | 3015 |
| Form1, `Style = 1` | 360 | 3015 |
| Form2, saved `Style` 0, as loaded | 420 | 3015 |
| Form2, `Style = 1` | 360 | 3015 |
| Form2, `Style = 0` | 420 | 3015 |
| MDI form, saved `Style = 1`, as loaded | **570** | 2385 |
| MDI form, `Style = 0` | 420 | 2535 |
| MDI form, `Style = 1` | 360 | 2595 |

**What the rows show:**
- **A button-less bar saved with `Style = 1` read 570 twips at load:** 38 pixels. That's taller than the 420 of a bar
  saved with `Style` 0, where a change to `Style = 1` at run time gives 360. No rule here accounts for 570.
  [A button-less bar's height at load](#a-button-less-bars-height-at-load-its-saved-height-and-its-buttonheight-2026-12-15-7191-make-native-and-p-code-sp6)
  fits `Style` 0 bars only, and gives 420 for this one.
- **Once `Style` changed, the bar's history didn't matter.** It read 420 in `Style` 0 and 360 in `Style` 1, whichever
  `Style` it was saved with. A bar saved with `Style` 0 went back to 420.
- **An ordinary form's `ScaleHeight` didn't change with the bar.** The MDI form's area lost the bar's height as read,
  each time, and no Resize was raised.

**Not measured:**
- a bar saved with `Style = 1` and buttons, or with another `ButtonHeight`;
- any scaling but 96 dpi.

**HexIDE, on main at `0c1ee857c` (2026-12-16).** An MDI form with a button-less bar whose saved `Style` isn't 0
refuses before Initialize (`IDE/HexIDE.Runtime/MdiFormLayout.cs:55-59`). #7233 has the run-time change.

### An empty flat bar's height at load by ButtonHeight, and Style changed on bars whose two heights disagree (2026-12-17, #7210, #7233, `/make`, native and p-code, SP6)

**The question.** The section above found an empty bar saved with `Style = 1` 570 twips high at load, with no rule for
it. Is that a constant, the button height plus something, or the saved `Height`? And #7233's run-time change fits two
rules on rg's bar: `Style = 1` as the button height plus 2 pixels, or the saved `Height` less 4; `Style = 0` as the
larger of the saved `Height` and the button height plus 6 pixels. Which holds where the two disagree?

**The probe.** Built and run as rg was, with each bar's `Height`, `Style`, `ButtonHeight` and the form's `ScaleHeight`
read after `DoEvents`. Native and p-code logged the same lines, and every `Err.Number` was 0. `ButtonHeight` is saved in
HIMETRIC: 582 is 330 twips (22 pixels) and 1005 is 570 twips (38 pixels).
- **sa1, sa2 and sa3:** each has an MDI form with no menu and an ordinary form, each holding one button-less Toolbar
  saved with `Style = 1` and `Align = 1`.

| Project | Saved `ButtonHeight` | Saved `Height` | `Height` at load, MDI form | `Height` at load, ordinary form |
|---|---|---|---|---|
| sa1 | 582 (22 px) | 420 | 570 (38 px) | 570 |
| sa2 | 1005 (38 px) | 420 | **600 (40 px)** | 600 |
| sa3 | 582 (22 px) | 900 | **570** | 570 |

- **sb** is qm's MDI form: Toolbar1 on top, saved 420 high with `ButtonHeight = 1005`, and Toolbar2 at the bottom,
  saved 900 high with `ButtonHeight = 582`. Both have no buttons and `Style` 0. Each bar's `Style` was set to 1, then
  back to 0.

| Step | Toolbar1 `Height` | Toolbar2 `Height` | MDI `ScaleHeight` |
|---|---|---|---|
| `MDIForm1.Show` | 660 | 900 | 1395 |
| `Toolbar2.Style = 1` | 660 | **360** | 1935 |
| `Toolbar2.Style = 0` | 660 | **420** | 1875 |
| `Toolbar1.Style = 1` | **600** | 420 | 1935 |
| `Toolbar1.Style = 0` | **660** | 420 | 1875 |

**What the rows show:**
- **A `Style` change at run time sets the height from the button height alone:** 2 pixels over it for `Style = 1`
  (360 and 600), and 6 over it for `Style = 0` (420 and 660). Toolbar2's saved 900 didn't come back. Of #7233's two
  fits, "the button height plus 2" holds for `Style = 1`, and "the larger of the saved `Height` and the button height
  plus 6" fails for `Style = 0`: the saved `Height` is gone once `Style` changes.
- **At load, a `Style` 0 bar still reads the larger of the two,** as [A button-less bar's height at load](#a-button-less-bars-height-at-load-its-saved-height-and-its-buttonheight-2026-12-15-7191-make-native-and-p-code-sp6)
  found: Toolbar1 660, Toolbar2 900.
- **At load, a `Style = 1` bar ignores its saved `Height`:** sa1 and sa3 both read 570, saved 420 and 900. With a
  22-pixel button it read 38 pixels, and with a 38-pixel button 40. "The larger of the button height plus 2 and 38
  pixels" fits both rows, but two button heights can't settle a rule. Measured, but not settled.
- **An MDI form's area lost each change in full,** with no Resize. An ordinary form's `ScaleHeight` didn't change.

**Not measured:** a `Style = 1` bar at load with a button height between 22 and 38 pixels, or over 38; any scaling but
96 dpi.

**HexIDE, on main at `977b9b708` (2026-12-17).** An MDI form with an empty bar saved with `Style` other than 0 refuses
before Initialize (`IDE/HexIDE.Runtime/MdiFormLayout.cs:58-62`). A `Style` change at run time keeps an empty bar's
height (#7233).

### Controls held by a bar, and a bar control array, on an ordinary form (2026-12-17, #7309, #7310, `/make`, native and p-code, SP6)

**The question.** se1 and se2 measured a Toolbar holding a ComboBox, and a Toolbar control array, on an MDI form only
([Toolbars and StatusBars on every edge](an-mdi-form-with-a-menu-and-aligned-pictureboxes.md#toolbars-and-statusbars-on-every-edge-their-geometry-at-run-time-and-a-re-show-that-no-reading-fits-2026-12-17-5313-7210-7168-make-native-and-p-code-sp6)).
Does an ordinary form's bar do the same? Where does a held control sit when the form widens, when the placeholder under
it changes width, or when the bar is hidden? And what does `Load` add to a Toolbar array?

**The probe.** VB6 SP6 `/make`, native code and p-code, run on the guest's console at 96 dpi. **Native and p-code logged
the same lines,** apart from where Windows placed the form. Each form's client is 4560 by 3015, with no menu.
- **th1:** Form1's Toolbar1, on top and 420 high, has two buttons. The first is a placeholder (`Style = 4`,
  `Object.Width = 1500`). The bar holds Combo1 at 60, 30, 1500 by 315, over the placeholder, and Text1 at 3000, 30,
  900 by 285, past the buttons with no placeholder under it.
- **ta1:** Form1 has `Toolbar1(0)`, saved at `Top` 0, and `Toolbar1(1)`, saved at 420. Both have `Align = 1`, are 420
  high and have no buttons.

**th1.** Each step's reads came after the statement.

| Step | `Err` | Combo1 | Text1 | Other reads |
|---|---|---|---|---|
| `Form1.Show` | 0 | `Container` Toolbar1; 60, 30, 1500 by 315; `Visible` True | `Container` Toolbar1; 3000, 30, 900 by 285; `Visible` True | Toolbar1 at 0, 0, 4560 by 420. `Buttons(1)`: `Left` 0, `Width` 1500. `Buttons(2).Left` 1500.095. `Screen.ActiveControl` Combo1 |
| `Form1.Width = Form1.Width + 1500` | 0 | unchanged | unchanged | Toolbar1 6060 wide |
| `Toolbar1.Buttons(1).Width = 2400` | 0 | **unchanged, at 60** | unchanged | `Buttons(2).Left` 2399.811 |
| `Toolbar1.Visible = False` | 0 | **`Visible` False** | **`Visible` False** | `Screen.ActiveControl` raised 91 |
| `Toolbar1.Visible = True` | 91, see below | `Visible` True | `Visible` True | `Screen.ActiveControl` Combo1 |
| `Combo1.Move 300, 30` | 0 | at 300, 30 | unchanged | |

**The 91 after `Toolbar1.Visible = True` came from the row before.** The harness clears `Err` only at the end of a
step, and the previous step's `Screen.ActiveControl` read raised 91, which is why that read's line is missing from the
log. So this row doesn't show whether the assignment raised anything of its own. It took effect.

**ta1.** Every `Err.Number` was 0. Each element read 4560 by 420, and `ScaleHeight` stayed 3015.

| Step | `Toolbar1(0)` | `Toolbar1(1)` | `Toolbar1(2)` | `Controls.Count` |
|---|---|---|---|---|
| `Form1.Show` | `Top` 0 | 420 | | 2 |
| `Toolbar1(0).Visible = False` | 0, hidden | **0** | | 2 |
| `Load Form1.Toolbar1(2)` | 0, hidden | 0 | **0, hidden,** `TabIndex` 2 | 3 |
| `Toolbar1(2).Visible = True` | **420, hidden** | **420** | **0** | 3 |

**What the rows show:**
- **An ordinary form's Toolbar holds controls as an MDI form's does.** A held control's `Container` is the bar, and its
  `Left` and `Top` are inside it. Widening the form moved neither.
- **A held control doesn't follow the buttons.** The placeholder's width changed and `Buttons(2)` moved, but Combo1
  stayed at 60. Text1 loaded with no placeholder under it at all.
- **Hiding the bar hides what it holds.** Both held controls read `Visible` False, and no control had focus:
  `Screen.ActiveControl` raised 91. Shown again, both read True, and `Screen.ActiveControl` was Combo1.
- **A held control moves inside the bar** with `Move`.
- **A Toolbar array stacks by its saved positions,** and hiding one element closes the stack up, as se2's did on an
  MDI form.
- **`Load` adds an element hidden, at 0, 0 and the bar's size,** taking no space until it's shown.
- **Shown, the new element went outermost.** `Toolbar1(1)` moved in to 420, and the hidden `Toolbar1(0)` with it. All
  three read `Top` 0 at that moment, so this fits the tie reading recorded for MDI forms in
  [rc, rc2 and rd](an-mdi-form-with-a-menu-and-aligned-pictureboxes.md#rc-rc2-and-rd-several-controls-on-one-edge):
  the one just shown goes first. One row doesn't settle it for ordinary forms.

**Not measured:** a held control's events and its place in the tab order; a held Label or Image, which have no window;
a bar holding controls on the bottom edge; `Unload` of an array element; any scaling but 96 dpi.

**HexIDE, on main at `4eee02112` (2026-12-17).** Both forms refuse before `Form_Load`, from
`IDE/HexIDE.Runtime/VBLoader.cs:61`: "HexIDE cannot create Toolbar1 (MSComctlLib.Toolbar), which isn't implemented yet
(#1088)". For th1, it adds "HexIDE cannot create Combo1, inside Toolbar1". The same form with one plain Toolbar ran.

### Bars that hold nothing, on an ordinary form: the form's width, a button's Left, and wrapping (2026-12-17, #7344, #7345, `/make`, native and p-code, SP6)

**The question.** th1's bar, above, held controls. Does a bar that holds nothing follow the form's width too, and does
its button after a placeholder read the same `Left`? How do ordinary buttons' `Left` and `Width` read side by side, and
what does a bar do when the form is too narrow for its buttons?

**The probe.** VB6 SP6 `/make`, native code and p-code, run on the guest's console at 96 dpi. **Native and p-code logged
the same lines,** apart from where Windows placed the form. Each form's client is 4560 by 3015, with no menu, and each
bar is saved with `ButtonWidth = 609` and `ButtonHeight = 582`. No bar holds a control.
- **pb1:** Form1's Toolbar1, on top and 420 high, has two buttons. The first is a placeholder (`Style = 4`,
  `Object.Width = 1500`). Toolbar2, on the bottom and 420 high, has none.
- **pb2:** Form1's Toolbar1, on top, has four buttons: "Alpha", a separator (`Style = 3`), "Alpha" as a dropdown
  (`Style = 5`) and "Alpha".

**pb1.** Every `Err.Number` was 0, and `ScaleHeight` stayed 3015. Each read came after the step's statement.

| Step | Toolbar1 | Toolbar2 | Buttons |
|---|---|---|---|
| `Form1.Show` | 0, 0, 4560 by 420 | 0, 2595, 4560 by 420 | `(1)`: `Left` 0, `Top` 30.04725, `Width` 1500, `Height` 329.9528. `(2)`: `Left` 1500.095, `Top` 30.04725, `Width` 345.2599, `Height` 329.9528 |
| `Form1.Width = Form1.Width + 1500` | **6060** wide | **6060** wide | unchanged |
| `Toolbar1.Buttons(1).Width = 2400` | unchanged | unchanged | `(1).Width` 2400; `(2).Left` **2399.811** |
| `Form1.Width = Form1.Width - 3000` | **3060** wide, 420 high | **3060** wide | unchanged |

**pb2.** Every `Err.Number` was 0, and `ScaleHeight` stayed 3015. `Form1.Width = 1800` left the form 2040 wide, with a
client 1800 wide. Each cell is `Left`, `Top`, then `Width` by `Height`.

| Step | Toolbar1 | Button 1 | Button 2, the separator | Button 3, the dropdown | Button 4 |
|---|---|---|---|---|---|
| `Form1.Show` | 4560 by 660 | 0, 30.04725; 569.7638 by 569.7638 | 569.7638, 30.04725; 120.189 by 569.7638 | 689.9528, 30.04725; 794.8347 by 569.7638 | 1484.787, 30.04725; 569.7638 by 569.7638 |
| `Form1.Width = 1800` | **1800 by 1800** | unchanged | **0, 599.811; 120.189 by 74.83465** | **0, 675.2126**; 794.8347 by 569.7638 | **794.8347, 675.2126**; 569.7638 by 569.7638 |
| `Form1.Width = 6000` | 5760 by 660 | as at Show | as at Show | as at Show | as at Show |

**pb3,** run after the others: pb2's form again, with the bar's own `ButtonWidth` and `ButtonHeight` read too. Every
`Err.Number` was 0, and native and p-code logged the same lines.

| Step | `ButtonWidth`, `ButtonHeight` | Buttons |
|---|---|---|
| `Form1.Show` | 569.7638, 569.7638 | as pb2's at Show |
| `Toolbar1.Buttons.Add , "x", "Alphabet"` | **824.882**, 569.7638 | buttons 1, 4 and 5 824.882 wide, the separator 120.189, the dropdown 1049.953; `Left` 0, 824.882, 945.0709, 1995.024 and 2819.906; `Height` 569.7638 each |
| `Toolbar1.Buttons.Remove 5` | 569.7638, 569.7638 | as at Show |

**What the rows show:**
- **A bar that holds nothing follows the form's width, as th1's did,** on the top edge and the bottom alike, when the
  form widens and when it narrows.
- **Its button after a placeholder reads th1's values:** 1500.095 after 1500, and 2399.811 after 2400.
- **The bar's `ButtonWidth` and `ButtonHeight` read what its buttons read** (pb3): 569.7638, then 824.882 once the
  wider caption came, and 569.7638 again once it went.
- **In pb2, each `Left` is where the button before it ends,** to the printed digits: 569.7638, then 689.9528, then
  1484.787. Added as decimals, 569.7638 + 120.189 + 794.8347 is 1484.7875.
- **A bar too narrow for its buttons wraps.** The separator went to a row of its own at 0, 599.811, and read 74.83465
  high. Buttons 3 and 4 went to the row below it.
- **The wrapped bar read 1800 high,** more than its rows reach: button 4 ends at 1244.976. **That resisted
  explanation.** Widened again, the bar went back to one row, 660 high.

**Not measured:** how a wrapped bar draws; `Wrappable = False`; a bar narrower than its buttons that doesn't wrap;
session 0 against the console for these widths; any scaling but 96 dpi.

**HexIDE, measured headless on 2026-12-17 on #7309's branch, which leaves a bar that holds nothing as main at
`f1a05cd9f` has it.** pb1's Toolbar1 read `Width` 4560 after the widen (#7344), and `Buttons(2).Left` 1500, then 2400
(#7345).

### Where a wrapping bar breaks its rows, and its Height (2026-12-18, #7356, `/make`, native and p-code, SP6)

**The question.** pb2, above, put its separator on a row of its own and read 1800 high, more than its rows reach.
Where does a bar break its rows around separators and placeholders, and what decides its Height?

**The probe.** VB6 SP6 `/make`, native code and p-code, run on the guest's console at 96 dpi. **Native and p-code
logged the same lines in all ten projects.**
- **The bar:** each Form1 has a top Toolbar1, 4560 wide, that holds nothing. `Wrappable` is True unless said.
- **The steps:** Show, then `Form1.Width = 1800`, which leaves the client 1800 wide (120 px), as in pb2. Every
  `Err.Number` was 0, and every bar read `Width` 1800 after the narrowing.
- **The buttons:**
  - A: captioned "Alpha", 569.7638 wide (38 px);
  - s: a separator, 120.189 (8 px);
  - p: a placeholder, `Width` 600 (40 px);
  - d: an "Alpha" dropdown, 794.8347 (53 px).

  So three A's (114 px) fit a 120 px row, and A A s A (122 px) doesn't.

**The rows, after the narrowing.** At Show, every bar was one row and 660 high. Each row below lists its buttons by
position. Every first row is at `Top` 30.04725, and a button is 569.7638 high.

| | Buttons | Rows: buttons, at `Top` | Height |
|---|---|---|---|
| w1 | A A A A A | 1-3; 4-5 at 599.811 | 1230 |
| w6 | s A A A A | 1-3, the separator first; 4-5 at 599.811 | 1230 |
| w0 | A s d A, pb2's | 1; **2 alone at 599.811, 74.83465 high**; 3-4 at 675.2126 | 1800 |
| w2 | A A s A A | 1-2; **3 alone at 599.811, 74.83465 high**; 4-5 at 675.2126 | 1800 |
| w3 | A s A A A | 1; **2 alone at 599.811, 74.83465 high**; 3-5 at 675.2126 | 1800 |
| w4 | A A A s A | 1-3; **4 alone at 599.811, 74.83465 high**; 5 at 675.2126 | 1800 |
| w5 | A s A s A A | 1-3, the first separator kept; **4 alone at 599.811, 74.83465 high**; 5-6 at 675.2126 | 1800 |
| w8 | A A p A | 1-2; **3 alone at 599.811, 390.0473 high and still 600 wide**; 4 at 989.8583 | 1800 |
| w7 | A A A A s | 1-3; 4 at 599.811; **5 alone at 1170.142, 74.83465 high** | 2370 |
| w9 | A A s A A, `Wrappable = False` | one row, with button 5 at `Left` 1830.047, past the client | 660 |

In every row, each `Left` was the end of the button before it, starting from 0. A separator or placeholder alone on
its row was at `Left` 0.

**What the rows show:**
- **With no separator in it, a row holds as many buttons as fit** (w1): three of 38 px in 120.
- **A row that overflows breaks at the last separator in it, and that separator takes a row of its own** (w0, w2, w3,
  w5). The separator's row is 74.83465 high (5 px), at `Left` 0, and the next row starts 5 px below its top. The same
  happens when the separator is itself the button that overflows (w4).
- **A separator first in the row isn't a break** (w6). It stayed there, and the row broke before the button that
  overflowed, as in w1.
- **A placeholder at the break takes a row of its own too** (w8). That row is 390.0473 high (26 px), and the
  placeholder keeps its 600 width.
- **`Wrappable = False` doesn't break at all** (w9). The bar stayed 660 high, and its buttons ran past the client.
- **The Heights fit 38 px for every row, plus 6,** when a separator's or placeholder's own row counts as a full 38:
  1230 is two rows, and 1800 is three. That's why pb2's bar read 1800.
- **w7 doesn't fit.** Its separator came last, after a break, and went to a row of its own though it fitted after
  button 4. Its 2370 is four rows, one more than it shows. **That resisted explanation,** so the Height fit isn't a
  rule yet.

**Not measured:**
- a wrap at load, from a form saved narrower;
- how a wrapped bar draws;
- a flat bar (`Style = 1`), and captions to the right;
- a bar holding controls;
- other widths, and more rows;
- session 0, and any scaling but 96 dpi.

**HexIDE on main at `13d4f7f7e`, read, not run:** `ToolbarItems.Position`
(`IDE/HexIDE.Runtime/BuiltinControls/ToolbarItems.cs:173-189`) breaks a row before whichever button overflows, and
treats a separator like any other button. That gives w1's, w6's and w9's rows. At every break at a separator or
placeholder (w0, w2 to w5, w7 and w8), it would place the buttons differently (#7356).

### A bar at Align 0, 3 or 4 on an ordinary form (2026-12-18, #7378, `/make`, native and p-code, SP6)

**The question.** Every row above is for a bar on the top or bottom edge. Where does a bar at `Align` 0 (none), 3
(left) or 4 (right) sit, and how big is it? Where are its buttons, and where are the controls it holds? Each is read at
Show, after the form changes size, and after a placeholder's width changes.

**The probe.** VB6 SP6 `/make`, native code and p-code, run on the guest's console at 96 dpi. **Native and p-code logged
the same lines.** Each form's client is 4560 by 3015, with no menu. Every bar is th1's, and pb1's top bar (above),
with only `Align` changed. It's saved at 0, 0, 4560 by 420, with two buttons: a placeholder (`Style = 4`, `Object.Width = 1500`), then a
plain button with no caption.
- **n0, n3 and n4:** the bar at `Align` 0, 3 or 4, holding nothing.
- **h0, h3 and h4:** the same bar holding th1's two controls. Combo1 is at 60, 30, 1500 by 315, and Text1 at 3000, 30,
  900 by 285.

Each step's reads came after the statement, and every `Err.Number` was 0. Each project holding controls gave the same
bar and button reads as the project at its `Align` holding nothing.

**The bar's `Left`, `Top`, `Width` and `Height`, in twips:**

| Step | Client | `Align` 0 | `Align` 3 | `Align` 4 |
|---|---|---|---|---|
| `Form1.Show` | 4560 by 3015 | 0, 0, 4560, 420 | 0, 0, 4560, 3015 | 0, 0, 4560, 3015 |
| `Form1.Width = Form1.Width + 1500` | 6060 by 3015 | 0, 0, 4560, 420 | 0, 0, 4560, 3015 | **1500**, 0, 4560, 3015 |
| `Form1.Height = Form1.Height + 900` | 6060 by 3915 | 0, 0, 4560, 420 | 0, 0, 4560, **3915** | 1500, 0, 4560, **3915** |
| `Toolbar1.Buttons(1).Width = 2400` | 6060 by 3915 | unchanged | unchanged | unchanged |

**The buttons' `Left`, `Top`, `Width` and `Height`, the same at every `Align`.** `ButtonWidth` read 345.2599 and
`ButtonHeight` 329.9528 throughout.

| Step | `Buttons(1)` | `Buttons(2)` |
|---|---|---|
| `Form1.Show`, and after both resizes | 0, 30.04725, 1500, 329.9528 | 1500.095, 30.04725, 345.2599, 329.9528 |
| `Toolbar1.Buttons(1).Width = 2400` | 0, 30.04725, 2400, 329.9528 | 2399.811, 30.04725, 345.2599, 329.9528 |

**The held controls (h0, h3 and h4).** They read the same at every step and every `Align`. Combo1: `Container`
Toolbar1, at 60, 30, 1500 by 315. Text1: `Container` Toolbar1, at 3000, 30, 900 by 285. Both read `Visible` True.

**What the rows show:**
- **At `Align` 0 the bar kept its saved place and size** through both resizes. pb1's and th1's top bars widened with
  their forms, to 6060.
- **At `Align` 3 and 4 the bar kept its saved `Width` of 4560 and took the client's height,** following it to 3915. It
  didn't follow the form's width.
- **At `Align` 4 the bar's right edge stayed on the client's right edge.** Its `Left` was the client's width less its
  own 4560: 0, then 1500.
- **The buttons read as pb1's top bar's did, at every `Align`:** one row along the bar's top, with the same `Left`,
  `Top`, `Width` and `Height` before and after the placeholder's change.
- **The held controls stayed where they were saved, inside the bar,** at every `Align`, as th1's did on top.

**Not measured:**
- a left or right bar saved narrower than its buttons, or with more buttons than fit;
- captioned buttons, a flat bar, and `Wrappable = False`;
- a left or right bar beside another aligned control;
- hiding the bar;
- an MDI form;
- session 0, and any scaling but 96 dpi.

**HexIDE on main at `de03870c1`, read, not run:** the runtime's reader refuses every `Align` but 1 and 2 for a Toolbar
(`IDE/HexIDE.Runtime/Components/InBox/ToolbarComponentClass.cs:105`), so all six of these forms stop before
`Form_Load`. #7378 saw that refusal in the running IDE for th1's form at `Align` 0 and 3.

### An empty flat bar's height at load for three more button heights, and on the bottom edge (2026-12-22, #7268, `/make`, native and p-code, SP6)

**The question.** [The section on an empty flat bar](#an-empty-flat-bars-height-at-load-by-buttonheight-and-style-changed-on-bars-whose-two-heights-disagree-2026-12-17-7210-7233-make-native-and-p-code-sp6)
found 570 (38 px) for a 22-pixel button and 600 (40 px) for a 38-pixel one. "The larger of the button height plus 2
and 38 pixels" fitted both. Does that hold between and above them, and on the bottom edge?

**The probe.** VB6 SP6 `/make`, native code and p-code, run on the guest's console at 96 dpi. Each of sa4 to sa7 is an
ordinary form holding one button-less Toolbar, saved with `Style = 1` and `Height = 420`. `Height`, `Top` and
`ButtonHeight` were read in `Form_Load` and again after Show. **Native and p-code logged the same lines, the two reads
agreed, and every `Err.Number` was 0.**

| Project | Edge | Saved `ButtonHeight` | `Height` at load | `ButtonHeight` read |
|---|---|---|---|---|
| sa4 | top | 688 (26 px) | **420 (28 px)** | 390.0478 |
| sa5 | top | 847 (32 px) | **510 (34 px)** | 480.1895 |
| sa6 | top | 1270 (48 px) | **750 (50 px)** | 720.0006 |
| sa7 | bottom (`Align = 2`, `Top` 2595 saved) | 582 (22 px) | 570 (38 px), `Top` 2445 | 329.9533 |

**What the rows show:**
- **For 26, 32 and 48 pixels the bar is the button height plus 2 pixels,** as for 38. There's no 38-pixel floor: sa4
  read 28 pixels. sa4's 420 matches its saved `Height` too, but sa5 and sa6, saved at the same 420, didn't keep it.
- **The bottom edge reads as the top edge did** for a 22-pixel button: 570, with `Top` moved up to keep the bar on the
  client's bottom.
- **What resisted explanation: a 22-pixel button gives 38 pixels,** sa1 to sa3 and sa7, not the 24 that "plus 2" gives.
  Every other button height measured fits "plus 2". (no rule fits)
- **The empty bar's `ButtonHeight` reads a little over the saved HIMETRIC,** as #7267 found for 582 and 1005: 688 gives
  390.0478 against 390.0472 by 688 × 1440 / 2540, 847 gives 480.1895 against 480.1890, and 1270 gives 720.0006 against
  720.

**Not measured:** button heights between 22 and 26 pixels, a `Style = 1` bar with buttons, an MDI form for these three
heights, and any scaling but 96 dpi.

### An empty flat bar's height by `ButtonHeight`, from 16 to 39 pixels, and on an MDI form (2026-12-25, #7824, `/make`, native and p-code, SP6)

**The question.** Buttons of 26, 32, 38 and 48 pixels gave a bar 2 pixels taller than they are, and 22 pixels gave 38. Where does it change, and does an MDI form do the same?

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB, 96 dpi, MSCOMCTL.OCX 6.01.9782. Each form holds one button-less
Toolbar saved with `Style = 1`, `Align = 1` and `Height = 420`. `Height` and `ButtonHeight` were read after `Load` and again after `Show`, and agreed. Each `ButtonHeight` was tried on an ordinary form and on
an MDI form of its own project, and **the two gave the same in every row.** Native and p-code logged the same lines.

| Saved `ButtonHeight` | `ButtonHeight` read | `Height` |
|---|---|---|
| 423 (16 px) | 329.9533 (22 px) | 570 (38 px) |
| 529 (20 px) | 329.9533 (22 px) | 570 (38 px) |
| 556 (21 px) | 329.9533 (22 px) | 570 (38 px) |
| 582 (22 px) | 329.9533 (22 px) | 570 (38 px) |
| 609 (23 px) | 345.2604 (23 px) | 375 (25 px) |
| 635 (24 px) | 360.0005 (24 px) | 390 (26 px) |
| 661 (25 px) | 374.7407 (25 px) | 405 (27 px) |
| 688 (26 px) | 390.0478 (26 px) | 420 (28 px) |
| 794 (30 px) | 450.1423 (30 px) | 480 (32 px) |
| 952 (36 px) | 540.2841 (36 px) | 570 (38 px) |
| 979 (37 px) | 555.0242 (37 px) | 585 (39 px) |
| 1005 (38 px) | 569.7643 (38 px) | 600 (40 px) |
| 1032 (39 px) | 585.0715 (39 px) | 615 (41 px) |
| no line | 329.9533 (22 px) | 570 (38 px) |

- **22 pixels is the least a button can be** on these bars, which have no image list and the default font. A smaller saved `ButtonHeight`, or none, reads 22 pixels.
- **At that least height the bar is 38 pixels, and above it the button's height plus 2.** So a 23-pixel button gives a *shorter* bar than a 22-pixel one, 25 pixels.
  (discriminating: 609 (23 px); rules out a floor of 38 pixels for the bar)
- That settles "what resisted explanation" in the section above, as far as where it changes. Why 22 gives 38 isn't known.

**Other shapes:**

| The bar | 16 px | 22 px | 24 px | 25 px | 32 px |
|---|---|---|---|---|---|
| alone, from the table above | 570 | 570 | 390 | 405 | 510, measured before |
| above a 38-pixel one on the same edge | 570, the other 600 at 570 | | 390, the other 600 at 390 | 405, the other 600 at 405 | |
| on the bottom edge | 570 | 570, measured before | 390 | 405 | |
| on a form in pixels, read in pixels | 38 | 38 | 26 | | 34 |
| `Style = 0`, not flat | 420 | 420 | 450 | | |

- **Neither another bar, nor the edge, nor the form's scale changes it.**
- **A bar that isn't flat has no jump** in the three heights tried: it's the button's height plus 6 pixels, 28, 28 and 30. (scope: the rows above)

**Not measured:** a bar with buttons, an image list or another font; a button over 48 pixels; any scaling but 96 dpi.

**In HexIDE,** by #7824, read on main `c0ee1f7b4`: an empty flat bar's `Height` and `ButtonHeight` are refused for any saved `ButtonHeight` but five.

### A wrapping bar whose separator or placeholder comes after a break (2026-12-22, #7399, `/make`, native and p-code, SP6)

**The question.** In [where a wrapping bar breaks its rows](#where-a-wrapping-bar-breaks-its-rows-and-its-height-2026-12-18-7356-make-native-and-p-code-sp6),
w7's separator came last, after a break, and took a row of its own though it fitted after button 4. Its bar read four
rows' height while showing three. These shapes separate "last" from "after a break".

**The probe.** That section's harness: the same bar and buttons, Show, then the client narrowed to 1800 twips (120 px).
The projects were built as w8 to w13. Here they're called **w10 to w15**, since that section already has a w8 and a w9.
**Native and p-code logged the same lines, and every `Err.Number` was 0.** At Show, every bar was one row and 660 high.

| | Buttons | Rows after the narrowing: buttons, at `Top` | Height |
|---|---|---|---|
| w10 | A A A A A s | 1-3; 4-5 at 599.811; **6 alone at 1170.142, 74.83465 high** | 2370 |
| w11 | A A A A s A | 1-3; 4 at 599.811; **5 alone at 1170.142, 74.83465 high**; 6 at 1244.976 | 2370 |
| w12 | A A A A s s | 1-3; 4 at 599.811; **5 alone at 1170.142, 74.83465 high**; 6 at 1244.976, **569.7638 high** | 2370 |
| w13 | A A A s | **one row**: the separator at `Left` 1709.858, ending at 1830.047, past the 1800 client | 660 |
| w14 | A A A A p | 1-3; 4 at 599.811; **5 alone at 1170.142, 390.0473 high**, still 600 wide | 2370 |
| w15 | A A A A s, w7's buttons, the client narrowed to 2400 (160 px) | one row | 660 |

Every first row is at `Top` 30.04725, and a button is 569.7638 high. The `Left`s, as printed after the narrowing:

| Row | Its buttons' `Left` |
|---|---|
| the first, w10 to w12 and w14 | 0, 569.7638, 1140.095 |
| the only one, w13 | 0, 569.7638, 1140.095, 1709.858 |
| the only one, w15 | 0, 569.7638, 1140.095, 1709.858, 2280.189 |
| the second, w10 | 0, 569.7638 |
| every other later row | 0 |

**What the rows show:**
- **A separator after a break takes a row of its own even where it fits** (w10, w11, and w7 above). In w10 it would
  have fitted after buttons 4 and 5 (84 of 120 px), and in w11 between buttons 4 and 6.
- **A separator that would overflow the first row, with no break before it, doesn't wrap** (w13). The bar stayed one
  row, and the separator ran past the client.
- **With room for the whole bar there's no break** (w15). w7's separator row comes from the break, not from being last.
- **A second separator straight after a separator's row sits on the next row at full height** (w12), as a separator in
  a row does.
- **A placeholder after a break takes a row of its own, as one at the break does** (w14), 390.0473 high.
- **A fit for every Height in both sections:** 38 pixels a row, plus 6, counting a separator's or placeholder's own row
  as a full row, and **one more row when the bar's last row is such a row** (w7, w10, w14). w11 and w12 end on a full
  row and need no extra one. All four new wrapped bars read 2370, four rows each. It's a fit for these 16 rows, not a
  rule.
- **What resisted explanation:** why a separator after a break doesn't stay in a row that has room, when one before any
  break does (w5's first separator, above). (no rule fits)

**Not measured:** a separator after two breaks, a dropdown after a break, wider clients with more rows, a flat bar, and
any scaling but 96 dpi.

### The wrap rule at more widths, and each button's place (2026-12-25, #7863, `/make`, native and p-code, SP6)

**The question.** [One rule for a wrapped bar's rows](#one-rule-for-a-wrapped-bars-rows-at-more-widths-2026-12-22-7863-make-native-and-p-code-sp6),
below, was fitted to bars at some widths. Does it hold at the ones #7863 also named, and what are the buttons' own `Left`, `Width` and `Height`?

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB, 96 dpi, as in that section: the buttons added by the program, the form
widened to 8000 twips and then narrowed. Native and p-code logged the same lines.

**The rule gave the rows and the bar's `Height` in all 20,** checked by a script: AAAAs at 120, 121 and 200 pixels, AAAAsA at 120 and 200, AAAs at 120, 121, 140, 160 and 200, AAAAp at 120 and 160, AsAAAsA at 120 and 121, and at 120 the five others below and AAAAAAAAAsA.

Each button as `Left`, `Top`, width × height, in twips:

| Buttons | Client, pixels | The buttons, in order | Height |
|---|---|---|---|
| A A A A s | 200 | 0, 30.04725, 569.7638 × 569.7638; 569.7638, 30.04725, 569.7638 × 569.7638; 1140.095, 30.04725, 569.7638 × 569.7638; 1709.858, 30.04725, 569.7638 × 569.7638; 2280.189, 30.04725, 120.189 × 569.7638 | 660 |
| A A A A s A | 200 | 0, 30.04725, 569.7638 × 569.7638; 569.7638, 30.04725, 569.7638 × 569.7638; 1140.095, 30.04725, 569.7638 × 569.7638; 1709.858, 30.04725, 569.7638 × 569.7638; 2280.189, 30.04725, 120.189 × 569.7638; 2399.811, 30.04725, 569.7638 × 569.7638 | 660 |
| A A A s | 160 | 0, 30.04725, 569.7638 × 569.7638; 569.7638, 30.04725, 569.7638 × 569.7638; 1140.095, 30.04725, 569.7638 × 569.7638; 1709.858, 30.04725, 120.189 × 569.7638 | 660 |
| A A A s | 200 | 0, 30.04725, 569.7638 × 569.7638; 569.7638, 30.04725, 569.7638 × 569.7638; 1140.095, 30.04725, 569.7638 × 569.7638; 1709.858, 30.04725, 120.189 × 569.7638 | 660 |
| A A A A p | 160 | 0, 30.04725, 569.7638 × 569.7638; 569.7638, 30.04725, 569.7638 × 569.7638; 1140.095, 30.04725, 569.7638 × 569.7638; 1709.858, 30.04725, 569.7638 × 569.7638; 2280.189, 30.04725, 600 × 569.7638 | 660 |
| A A A s p A | 120 | 0, 30.04725, 569.7638 × 569.7638; 569.7638, 30.04725, 569.7638 × 569.7638; 1140.095, 30.04725, 569.7638 × 569.7638; 1709.858, 30.04725, 120.189 × 569.7638; 0, 599.811, 600 × 390.0473; 0, 989.8583, 569.7638 × 569.7638 | 1800 |
| A A A A s d | 120 | 0, 30.04725, 569.7638 × 569.7638; 569.7638, 30.04725, 569.7638 × 569.7638; 1140.095, 30.04725, 569.7638 × 569.7638; 0, 599.811, 569.7638 × 569.7638; 0, 1170.142, 120.189 × 74.83465; 0, 1244.976, 794.8347 × 569.7638 | 2370 |
| A A A A A A A s | 120 | 0, 30.04725, 569.7638 × 569.7638; 569.7638, 30.04725, 569.7638 × 569.7638; 1140.095, 30.04725, 569.7638 × 569.7638; 0, 599.811, 569.7638 × 569.7638; 569.7638, 599.811, 569.7638 × 569.7638; 1140.095, 599.811, 569.7638 × 569.7638; 0, 1170.142, 569.7638 × 569.7638; 0, 1739.906, 120.189 × 74.83465 | 2940 |
| A A A p | 120 | 0, 30.04725, 569.7638 × 569.7638; 569.7638, 30.04725, 569.7638 × 569.7638; 1140.095, 30.04725, 569.7638 × 569.7638; 1709.858, 30.04725, 600 × 569.7638 | 660 |
| A A s | 120 | 0, 30.04725, 569.7638 × 569.7638; 569.7638, 30.04725, 569.7638 × 569.7638; 1140.095, 30.04725, 120.189 × 569.7638 | 660 |

- **A dropdown after a break is a button's height,** 569.7638, and 794.8347 wide.
- **A separator that stays in a row has the row's height,** and 74.83465 on a row of its own. Its width is 120.189 in both.

### Separate bars sharing an edge of an ordinary form (2026-12-22, #7402, `/make`, native and p-code, SP6)

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-22 (hexide-int). `Form1`'s client is 6000 by 4005 twips. Each bar is 420 high with no buttons. The two builds logged the same lines. The last
project is the exception, below. Every bar's `Top`:

| Two top bars, saved at 0 and 420 | BarA | BarB |
|---|---|---|
| shown | 0 | 420 |
| `BarA.Visible = False` | 0, hidden | **0** |
| `BarA.Visible = True` | 0 | 420 |
| `BarB.Visible = False` | 0 | 420, hidden |
| `BarB.Visible = True` | 0 | 420 |

Saving BarB's block first, still at 420, gave the same reads. So did a PictureBox 600 high in BarB's place.

| Two bottom bars, saved at 3580 and 3160 | BarA | BarB |
|---|---|---|
| shown | 3580 | 3160 |
| `BarA.Visible = False` | 3580, hidden | **3585** |
| `BarA.Visible = True` | 3580 | 3165 |
| `BarB.Visible = False` | 3580 | 3165, hidden |
| `BarB.Visible = True` | 3580 | 3165 |
| the form 600 taller | 4185 | 3765 |

`ScaleHeight` stayed 4005 through every hide and show: an aligned bar takes nothing from it.

**The PictureBox first,** 600 high at 0, and the bar at 600: as p-code the bar went to 0 when the PictureBox hid, and
back to 600. The native EXE stopped answering after its first line and was ended after 30 and then 45 seconds, in both
runs. That isn't explained.

**So separate bars close up and reopen as a bar array's elements do** (scope: the rows above).

### `Load` of new elements into a Toolbar array on an ordinary form (2026-12-22, #7400, `/make`, native and p-code, SP6)

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-22 (hexide-int). The two builds logged the same lines. `Toolbar1(0)` and `(1)` are saved on one edge, 420 high. Every read is `Top`.

| Top edge | (0) | (1) | (2) | (3) |
|---|---|---|---|---|
| shown | 0 | 420 | | |
| `Load (2)`, `Load (3)` | 0 | 420 | 0, hidden | 0, hidden |
| **(3) shown first** | 420 | 840 | 420, hidden | **0** |
| then (2) shown | 840 | 1260 | **420** | 0 |
| `Unload (3)` | 420 | 840 | 0 | |
| `Unload (2)` | 0 | 420 | | |
| or, **(2) shown first** | 420 | 840 | **0** | 0, hidden |
| then (3) shown | 840 | 1260 | 420 | **0** |

| Bottom edge | (0) | (1) | (2) |
|---|---|---|---|
| shown | 3580 | 3160 | |
| `Load (2)` | 3580 | 3160 | 3580, hidden |
| (2) shown | 3165 | 2745 | **3580** |
| (0) hidden | 3165, hidden | 3165 | 3580 |
| (0) shown again | 3165 | 2745 | 3580 |
| `Unload (2)` | 3585 | 3165 | |

Hiding (2) and showing it again on the top edge put it back at 0. `Unload (1)`, an element saved in the .frm, raised
362 and changed nothing. An element loaded from a bar with two saved buttons had both of them, at the same places.

**What fits every row here:** the order on an edge is fixed, and showing or hiding a bar never changes it. (**Overturned the same day:** that holds with one bar hidden at a time, as in these rows. With two hidden together, or an inner
bottom bar that wraps, the order can change. See
[the rule](several-toolbars-on-one-edge-their-order-and-where-a-hidden-one-is.md).) Each newly loaded
element goes outside every bar already there. A hidden bar keeps its place in that order, takes no space, and reads the
`Top` it would have there. (discriminating: `then (2) shown`; rules out the bar just shown always going outermost)
(2), loaded before (3), lands inside it whichever is shown first. The same order gives ta1's reads above, where the
page left "the one just shown goes first" open for ordinary forms, and the separate bars' reads in the section before
this one. That was checked by computing the `Top` of every bar in all 17 steps, within the 5 twips by which a bottom bar's
saved `Top` differs from a computed one.

**Not measured:** `Load` on an MDI form.

### `Load` of a Toolbar element on an MDI form, at each `Align`, and from a template that has been changed (2026-12-25, #8371, `/make`, native and p-code, SP6)

**The question.** `Load` of a new element was measured on an ordinary form's top and bottom edges, from a bar with plain buttons that nothing had touched. What about an MDI form, the other three `Align`s, and a template that holds
a control, has pictures, wraps, was moved, was hidden or was changed by the program?

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB, 96 dpi, MSCOMCTL.OCX 6.01.9782. Twelve projects. Each form is 6000 by 4000
inside, with a Toolbar array saved on it, each bar with two captioned buttons unless the row says so. The form was shown, the next element was loaded, and then its `Visible` was set to True. Native and p-code logged the same lines.

Each cell gives `Top`, or `Left` for the left and right edges:

| The template | Shown | after `Load` | after `Visible = True` |
|---|---|---|---|
| an MDI form, `(0)` on top | (0) 0 | (0) 0, (1) 0 hidden | (0) 660, (1) 0 |
| an MDI form, `(0)` at the bottom | (0) 3345 | (0) 3345, (1) 3345 hidden | (0) 2685, (1) 3345 |
| an MDI form, `(0)` and `(1)` on top | (0) 0, (1) 660 | (0) 0, (1) 660, (2) 0 hidden | (0) 660, (1) 1320, (2) 0 |
| `Align` 0 | (0) 0 | (0) 0, (1) 0 hidden | (0) 0, (1) 0 |
| `Align` 3, the left edge | (0) 0 | (0) 0, (1) 0 hidden | (0) 6000, (1) 0 |
| `Align` 4, the right edge | (0) 0 | (0) 0, (1) 0 hidden | (0) -6000, (1) 0 |
| `(0)` holds a TextBox | (0) 0 | (0) 0, (1) 0 hidden | (0) 660, (1) 0 |
| an ImageList, and pictures on the buttons | (0) 0 | (0) 0, (1) 0 hidden | (0) 660, (1) 0 |
| 12 buttons in two rows | (0) 0 | (0) 0, (1) 0 hidden | (0) 1230, (1) 0 |
| `(0)` changed in `Form_Load`, see below | (0) 0 | (0) 0, (1) 0 hidden | (0) 660, (1) 0 |
| `(0).Top = 1200` before the `Load` | (0) 660, (1) 0 | (0) 660, (1) 0, (2) 660 hidden | (0) 1320, (1) 0, (2) 660 |
| `(0)` hidden before the `Load` | (0) 0 hidden, (1) 0 | (0) 0 hidden, (1) 0, (2) 0 hidden | (0) 660 hidden, (1) 660, (2) 0 |

- **`Load` raised nothing in any of them, and the new element is hidden and stands where the template stands,** at its `Align`, size and place.
- **It copies the template as it is at that moment,** not as it was saved. In the row with changes, `Form_Load` had added a third button, given the first one the caption "Changed", and set `Enabled` False, `Wrappable` False, a `ToolTipText` and a
  `Tag`. The new element had all of them. (discriminating: that row; rules out a copy of what the file saved)
- **The buttons' pictures and the `ImageList` come too,** and so do the two rows of a bar that wraps.
- **A control that the template holds isn't copied.** The form had one control more after the `Load`, the bar.
- **An MDI form does the same as an ordinary one.**
- **Its place once shown follows [the rule for several bars on one edge](several-toolbars-on-one-edge-their-order-and-where-a-hidden-one-is.md):** it's sorted by the place it took from the template, and goes outside a bar it's level
  with. So it isn't always outermost. (discriminating: the row with `(0).Top = 1200`, where `(1)` stays outside it; rules out a new bar always going to the edge)
- **At `Align` 0** it lands on the template exactly.
- **A left or right bar** pushes the others inwards by its whole width, 6000 here, which puts them off the form.

**Four more shapes,** measured later the same day by the same probe:

| The template | After `Load` | Once shown |
|---|---|---|
| `T(0)` on top, 660 high. `T(1)` and `T(2)` loaded together | both hidden at 0 | whichever is shown last is outermost, at 0. Then comes the one shown before it, and then the template |
| the same at the bottom | both hidden at 3340 | the same, from the bottom edge up |
| inside a Frame or a PictureBox | hidden, **in the same container,** at the template's place, `Align` 0 | on top of the template exactly |
| with an `ImageList`, a `DisabledImageList` and a `HotImageList` | all three are bound, and the buttons have their `Image`, `Key` and `Enabled` | |

- **A loaded element can leave the container.** `Set T(1).Container = Form1` put it on the form at the same place, still at `Align` 0. `Align = 1` then worked, and put it on the top edge.

**Not measured:** `Load` in the IDE.

**In HexIDE,** by #8371, read on main `de6e35740`: each of these shapes is refused, naming #7400.

### Left and right bars: buttons that wrap, captions, a flat bar, and a top bar beside them (2026-12-22, #7432, `/make`, native and p-code, SP6)

**The probe.** Ten projects, VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-22 (hexide-int). The two builds logged the same lines. Each bar is saved at `Align` 3 or 4 on a form with a 6000 by 4005 client. A
button's `Left` and `Top` are in the bar's twips.

| Bar | Saved width | Button size | Buttons 1, 2 and 3 at |
|---|---|---|---|
| three buttons captioned "Alpha" | 1000 | 569.7638 by 569.7638 | 0, 30.04725; 0, 599.811; 0, 1170.142 |
| three buttons, no captions | 700 | 345.2599 by 329.9528 | 0, 30.04725; 345.2599, 30.04725; **0, 360** |
| the same, `Style = 1` | 1000 | the same | 0, 0; 345.2599, 0; **0, 329.9528** |
| the same, Wrappable = 0 | 1000 | the same | 0, 30.04725; 345.2599, 30.04725; **689.9528, 30.04725** |

`Align` 3 and 4 gave the same button places in every row. The buttons stayed put when the form grew.

**The bar itself:**

| | `Align` 3 | `Align` 4 |
|---|---|---|
| shown, saved 1000 wide | `Left` 0, `Width` 1000, `Height` 4000 | `Left` 5000 |
| the form 600 taller | `Height` 4605, `Width` 1005 | `Left` 4995, `Width` 1005 |
| then 900 wider | unchanged | `Left` 5895 |
| hidden, and shown again | unchanged | unchanged |

**Beside a top bar 420 high,** a bar 2505 wide started at `Top` 420, with `Height` 3585, on either side. Hiding the top
bar gave it `Top` 0 and the client's full height, and showing it put both back. The top bar kept the form's full width.

**So a left or right bar wraps its buttons at its own width,** unless `Wrappable` is False (discriminating:
`the same, Wrappable = 0`; rules out its buttons always staying in one row, as the wide bar measured on 12-18 did).

**Not measured:** `Align` 0, 3 or 4 on an MDI form, and two bars on one side.

### Side bars again: two on one side, no buttons, buttons changed at run time, and `Align` 0 (2026-12-25, #7432, `/make`, native and p-code, SP6)

**The question.** What the section above left: two bars on one side, and `Align` 0 on an MDI form. And the shapes left by [the bar at `Align` 0, 3 or 4](#a-bar-at-align-0-3-or-4-on-an-ordinary-form-2026-12-18-7378-make-native-and-p-code-sp6): no buttons, buttons added and removed at run time, and one saved lower than its buttons.

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB, 96 dpi, MSCOMCTL.OCX 6.01.9782. Forms 6000 by 4000 inside. Buttons are captioned
"Alpha", 569.7638 by 569.7638. Native and p-code logged the same lines. The one exception is named below.

**Two bars on one side.** A is saved 1000 wide at the edge, and B 700 wide inside it. Each cell is the bar's Left, Top and its width by height:

| | A | B |
|---|---|---|
| `Align` 3, shown | 0,0 1000 x 4000 | 1000,0 700 x 4000 |
| `Align` 3, A hidden | 0,0 1000 x 4000 | 0,0 705 x 4005 |
| `Align` 3, A shown again | 0,0 1000 x 4000 | 1005,0 705 x 4005 |
| `Align` 3, B hidden and shown | 0,0 1000 x 4000 | 1005,0 705 x 4005 |
| `Align` 3, the form 900 wider | 0,0 1000 x 4000 | 1005,0 705 x 4005 |
| `Align` 4, shown | 5000,0 1000 x 4000 | 4290,0 705 x 4005 |
| `Align` 4, A hidden | 5000,0 1000 x 4000 | 5295,0 705 x 4005 |
| `Align` 4, A shown again | 5000,0 1000 x 4000 | 4290,0 705 x 4005 |
| `Align` 4, B hidden and shown | 5000,0 1000 x 4000 | 4290,0 705 x 4005 |
| `Align` 4, the form 900 wider | 5895,0 1005 x 4005 | 5190,0 705 x 4005 |

- **They stand side by side,** and B closes up when A hides. Each keeps its own width to the pixel: 700 becomes 705 once the bar is moved.

**Buttons changed at run time, at `Align` 3 and 4,** on a bar 1000 wide:

| Step | What it does |
|---|---|
| no buttons | the bar is shown at its saved width and the form's height |
| three added by `Buttons.Add` | they wrap at the bar's width: `Top` 30.04725, 599.811 and 1170.142. The bar's size doesn't change |
| `Buttons.Remove 1`; `Buttons.Clear` | the others move up; the bar's size doesn't change |
| `Width = 2000`; `Width = 300` | no error, and the width stays the bar's own, 1005 |
| `Height = 1500` | error 387, "'Height' property can't be set on this control" |
| `Buttons.Remove 9`, with three buttons | error 35600, "Index out of bounds" |
| `Wrappable = True` on a bar saved False with three in a row | they wrap at once; False puts them back in one row |
| A s A p A, one of each kind | each on a row of its own: the separator 74.83465 high and the placeholder 390.0473. On a flat bar the separator is 120.189 high and the placeholder 599.811 |
| A d A, the middle one a dropdown | the dropdown is 794.8347 wide, on a row of its own |
| `Buttons(1).Visible = False` | the others move up. **The hidden button's `Left` and `Top` read numbers in the millions,** and native code and p-code gave different ones |

**A side bar saved hidden, beside a second one.** A was saved with `Visible = 0`, and B, 705 wide, was visible. Both named the same edge.

| | A, hidden | B |
|---|---|---|
| `Align` 3, loaded | 705,0 1005 x 4005 | 0,0 705 x 4000 |
| `Align` 4, loaded | 4290,0 1005 x 4005 | 5295,0 705 x 4000 |

- **The visible bar has the edge, and the hidden one already reads a place inside it.** Showing A left both where they read, and so did hiding it again. A bar hidden at run time, in the table above, went back to the edge when it was shown. (no rule fits)
- **Buttons added to a hidden bar wrap as they do on a visible one.**

**When a bar at `Align` 0 keeps its saved `Height`.** Each bar on an ordinary form, 4560 wide, read once shown:

| `ButtonHeight` in the file | Buttons in the file | Saved 200 high | Saved 900 high |
|---|---|---|---|
| 400, or 582 | none | 200 | 900 |
| 400, or 582 | two, no captions | 200 | 900 |
| 582 | a placeholder and a button | 200 | 900 |
| 609 | none | 405 | 405 |
| 609, or 1005 | two, no captions | 390 | 390 |
| 1005 | none | 630 | 630 |
| 1005 | a placeholder and a button | 390 | 390 |
| 582, 794, or 1005 | two captioned "Alpha" | **630** | **630** |

`ButtonHeight` is in HIMETRIC: 582 is 22 pixels, 609 is 23 and 1005 is 38. A button with no caption came out 22 pixels high whatever the file said, and a captioned one 38.

- **The saved `Height` is kept only while the button height is 22 pixels,** which is also what the bars saved at 400 read. A larger one in the file, or a button that needs more, and the bar takes 4 pixels plus its rows instead, up or down. This fits all 58 bars tried. (discriminating: the captioned bar saved at 1005, the very height its buttons need; rules out "sized again only if the file's `ButtonHeight` is wrong")
- **It explains the 420 kept on 12-18:** that bar was saved with `ButtonHeight = 582`, and its buttons have no captions.
- **The `Appearance` line and the saved `ButtonWidth` made no difference.**
- **`Buttons.Add` at run time ends it.** A bar kept at 900 went to 390 when a third plain button was added, and stayed there after `Buttons.Remove 1`.

**After that the height follows the buttons.** On a bar 1500 wide, saved 200, 420, 645, 900 or 1800 high with `ButtonHeight = 1005`:

| Step | The bar's height, whatever was saved |
|---|---|
| no buttons | 630 |
| two captioned buttons added; a third, which wraps | 630; 1200 |
| one removed; all removed | 630; 630 |

- **`Width` can be set at `Align` 0,** to whole pixels: 2000 gave 1995. At 300, three buttons stood on three rows and the bar was 1770 high.
- **`Height = 1500` raised nothing and changed nothing** on a bar that follows its buttons.

**On an MDI form there is no `Align` 0.** A Toolbar saved with it read `Align` 1 and took the top edge. `Align = 0` at run time raised nothing and left it at 1. `Align = 3` worked.

**Not measured:** an image list on a side bar; two bars on one side of an MDI form; `Height` set at run time on a bar that still has its saved height; a flat bar at `Align` 0.

### What sits below, or above, a bar whose buttons have wrapped (2026-12-22, #7817, `/make`, native and p-code, SP6)

**The question.** A wrapped bar reads more `Height` than its rows reach ([Where a wrapping bar breaks its
rows](#where-a-wrapping-bar-breaks-its-rows-and-its-height-2026-12-18-7356-make-native-and-p-code-sp6)). Does the next
control on the edge start at the wrapped bar's `Height`, or where its rows end?

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-22 (hexide-int). The two builds logged the same lines. Eight projects, each a form with a 6000 by 4005 client and two aligned controls. Before
`Show`, code gave one of them the buttons A A s A A, `w2`'s in that section: "Alpha", "Alpha", a separator, "Alpha",
"Alpha". Each bar was saved 420 high. Each step read both controls' properties and their windows' rectangles
(`GetWindowRect`), straight after the statement and after `DoEvents`. Every `Err.Number` was 0, `ScaleHeight` stayed 4005,
and **each window's rectangle matched its control's properties in every read.**

**These bars' blocks had no `Appearance` line, so their heights aren't what a bar saved by VB6 reads.** Those are at the end
of this section. Where each control goes is the same in both.

Two top bars, BarA outside BarB. Each cell is `Top`, then `Height`:

| Step | BarA, with the buttons | BarB, empty | BarA, empty | BarB, with the buttons |
|---|---|---|---|---|
| `Show`, straight after | 0, 390 high | 390, 420 high | 0, 630 high | 630, 390 high |
| `Show`, after `DoEvents` | 0, 630 high | 630, 420 high | 0, 630 high | 630, 630 high |
| the client narrowed to 1800 | 0, 1770 high | 1770, 390 high | 0, 390 high | 390, 1770 high |
| the first hidden | 0, 1770 high, hidden | 0, 390 high | 0, 390 high, hidden | 0, 1770 high |
| the first shown again | 0, 1770 high | 1770, 390 high | 0, 390 high | 390, 1770 high |
| the second hidden | 0, 1770 high | 1770, 390 high, hidden | 0, 390 high | 390, 1770 high, hidden |
| the second shown again | 0, 1770 high | 1770, 390 high | 0, 390 high | 390, 1770 high |
| widened to 6000 | 0, 630 high | 630, 390 high | 0, 390 high | 390, 630 high |
| narrowed to 1800 again | 0, 1770 high | 1770, 390 high | 0, 390 high | 390, 1770 high |

A control array's `B(0)` and `B(1)` in place of BarA and BarB gave the same numbers, both ways round.

Two bottom bars, and a top bar beside a left bar and above a PictureBox. BarA has the buttons in each:

| Step | bottom BarA, outside | bottom BarB | left bar under a top BarA | PictureBox under a top BarA |
|---|---|---|---|---|
| `Show`, straight after | 3615, 390 high | 3195, 420 high | 390, 3615 high | 390, 600 high |
| `Show`, after `DoEvents` | 3375, 630 high | 2955, 420 high | 630, 3375 high | 630, 600 high |
| the client narrowed to 1800 | 2235, 1770 high | 1845, 390 high | 1770, 2235 high | 1770, 600 high |
| the first hidden | 2235, 1770 high, hidden | 3615, 390 high | 0, 4005 high | 0, 600 high |
| the first shown again | 2235, 1770 high | 1845, 390 high | 1770, 2235 high | 1770, 600 high |
| the second hidden | 2235, 1770 high | 1845, 390 high, hidden | 1770, 2235 high, hidden | 1770, 600 high, hidden |
| the second shown again | 2235, 1770 high | 1845, 390 high | 1770, 2235 high | 1770, 600 high |
| widened to 6000 | 3375, 630 high | 2985, 390 high | 630, 3375 high | 630, 600 high |
| narrowed to 1800 again | 2235, 1770 high | 1845, 390 high | 1770, 2235 high | 1770, 600 high |

A control array gave the bottom rows too. In the last two projects BarA read as `wSep`'s BarA does.

**The next control starts at the wrapped bar's `Height`** (discriminating: the client narrowed to 1800; rules out the end
of the last row, 1245 twips). The bar's window really is 1770 high, so the space under the last row belongs to the bar. That
holds:
- for separate bars and for a control array;
- on the top edge and on the bottom, where the outer bar is placed by its whole `Height` from the client's bottom;
- for a left bar and for a PictureBox after it.

**A bar hidden while wrapped closes the stack up, and showing it opens the stack again,** as bars in one row do. Widened,
everything goes back to one row's places.

**The buttons** broke as `w2`'s did: 1 and 2, then the separator alone at 599.811, then 4 and 5 at 675.2126. A sixth button
added while narrow went on the last row, and moved nothing.

**What surprised:**
- **`Show` returns before the last layout.** Straight after it, a bar with the buttons read 390 high, and 630 after
  `DoEvents`, when the control below moved too. Every other step read the same before and after `DoEvents`.
- **An empty bar without the `Appearance` line doesn't keep 420.** Its height went to 390 when the form was narrowed, and
  stayed 390 when it was widened.

#### With the `Appearance` line VB6 always writes

**The bars above left out `Appearance = 1`,** which VB6 writes in every Toolbar's block, even at its default. That explains
what this run first left unexplained: bars 2 pixels shorter than the 660 and 1800 of the earlier section, and an empty bar
whose height was 630, then 390. Three of the projects were run again the same day with the line added and nothing else changed.
This is what bars saved by VB6 read:

| Step | top BarA, with the buttons | BarB, empty | top BarA, empty | BarB, with the buttons | bottom BarA, with the buttons | BarB, empty |
|---|---|---|---|---|---|---|
| `Show`, straight after | 0, 420 high | 420, 420 high | 0, 420 high | 420, 420 high | 3585, 420 high | 3165, 420 high |
| `Show`, after `DoEvents` | 0, 660 high | 660, 420 high | 0, 420 high | 420, 660 high | 3345, 660 high | 2925, 420 high |
| the client narrowed to 1800 | 0, 1800 high | 1800, 420 high | 0, 420 high | 420, 1800 high | 2205, 1800 high | 1785, 420 high |
| BarA hidden | 0, 1800 high, hidden | 0, 420 high | 0, 420 high, hidden | 0, 1800 high | 2205, 1800 high, hidden | 3585, 420 high |
| BarA shown again | 0, 1800 high | 1800, 420 high | 0, 420 high | 420, 1800 high | 2205, 1800 high | 1785, 420 high |
| BarB hidden | 0, 1800 high | 1800, 420 high, hidden | 0, 420 high | 420, 1800 high, hidden | 2205, 1800 high | 1785, 420 high, hidden |
| BarB shown again | 0, 1800 high | 1800, 420 high | 0, 420 high | 420, 1800 high | 2205, 1800 high | 1785, 420 high |
| widened to 6000 | 0, 660 high | 660, 420 high | 0, 420 high | 420, 660 high | 3345, 660 high | 2925, 420 high |
| narrowed to 1800 again | 0, 1800 high | 1800, 420 high | 0, 420 high | 420, 1800 high | 2205, 1800 high | 1785, 420 high |

**660 and 1800, as the earlier section has them, and an empty bar keeps its 420** (discriminating: the client narrowed to 1800;
rules out the 2 pixels coming from a second control on the form). The rule is the same: the next control starts at the wrapped
bar's `Height`.

What `Appearance` a bar saved without the line reads wasn't looked at.

**Not measured:** a wrapped left or right bar beside another control; a wrap at load; a flat bar; an MDI form; and
`Buttons.Add` that makes a new row while another bar is below.

### A program that moves an aligned bar (2026-12-22, #7402, `/make`, native and p-code, SP6)

**The question.** What do `Top`, `Left`, `Move`, `Height` and `Width` do to one of two bars sharing an edge?

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-22 (hexide-int). The two builds logged the same lines. Two bars on one edge of a form with a 6000 by 4005 client: BarA, outside and 660 high with five
buttons in one row, and BarB, empty and 420 high. Both have the `Appearance = 1` line. The statements ran in this order, each
read straight after and again after `DoEvents`, which never differed. Each cell is a `Top`. Every `Left` stayed 0, every
`Width` 6000, and neither `Height` changed.

| Statement | `Err` | top: BarA | BarB | bottom: BarA | BarB |
|---|---|---|---|---|---|
| as shown |  | 0 | 660 | 3345 | 2925 |
| `BarB.Top = 990`, or `BarB.Top = 2500` on the bottom | 0 | 0 | 660 | 3345 | 2925 |
| `BarB.Left = 300` | **387** | 0 | 660 | 3345 | 2925 |
| `BarA.Top = 1500` | 0 | 420 | 0 | 2925 | 3585 |
| `BarB.Move 200, 1200` | 0 | 0 | 660 | 3345 | 2925 |
| `BarB.Height = 900` | 0 | 0 | 660 | 3345 | 2925 |
| `BarB.Width = 2000` | **387** | 0 | 660 | 3345 | 2925 |
| `BarB.Top = 990`, again, or `BarB.Top = 2500` on the bottom | 0 | 0 | 660 | 3345 | 2925 |

A control array's `B(0)` and `B(1)` gave the top edge's numbers. 387 is "'Left' property can't be set on this control", or
'Width'.

- **Assigning `Top` can change the bars' order, and nothing else.** BarA, given a `Top` further from the edge than BarB's, went
  inside it, and the two were stacked again from the edge. Neither kept the `Top` it was given.
- **An assignment that leaves the order alone does nothing,** with no error.
- **`Move` counts for its `Top` too:** `BarB.Move 200, 1200` put BarB inside again. Its `Left` was ignored, with no 387.
- **`Height` is ignored** with no error, and `Left` and `Width` are 387.
- **The new order lasts.** The client was then narrowed until BarA's buttons wrapped, and every step read as it does for bars
  nobody moved.

**Where the order changes.** Three more projects, the same day and built the same two ways: two empty bars, each 420 high, on
the top edge, as a control array on the top edge, and on the bottom edge. Before every assignment BarA was put outside again.
On the top edge BarA was then at 0 and BarB at 420, and on the bottom edge at 3585 and 3165.

| Edge | Bar given a `Top` | Stays, or goes, **outside** at | Goes, or stays, **inside** at |
|---|---|---|---|
| top | BarA | -421 to 419, **420, 421** | **540**, 629 to 1200 |
| top | BarB | -421 to -15, 0, **1** | **100**, 209 to 1200 |
| bottom | BarA | 4400 down to 3166, **3165, 3164** | **3000**, 2746 to 2700 |
| bottom | BarB | 4400 down to 3586, 3585, **3584** | **3376**, 3375 to 2700, 0 |

- **The bars are ordered by `Top`, in whole pixels.** 421 twips is pixel 28, as 420 is, and 1 is pixel 0. 3164 and 3584 round
  up to the other bar's pixel. The screen was 15 twips a pixel.
- **In a tie, the bar just moved goes outside:** BarB at 1, and BarA at 420.
- Where the other bar ends plays no part (discriminating: BarA at 540, inside BarB's 420 to 840, had already gone inside).
- The control array read as separate bars did. Its native run was stopped a row early, before `B(1).Top = 0`.

**Not measured:** a `Top` from 422 to 539, or from 2 to 99; three bars; moving a hidden bar; a PictureBox among them; an MDI
form.

### Its sizes on a form scaled in pixels or a user scale (2026-12-22, #7717, `/make`, native and p-code, and `/runexit`, SP6)

**The question.** A control's sizes read in its container's unit. Do a Toolbar's, its `ButtonWidth` and `ButtonHeight`,
and each Button's place?

**The probe** (hexide-docs). A form 6000 by 3000 twips with BarA (`Align = 1`, 660 high, buttons "One" and "Two"), BarB
(`Align = 1`, saved 420 high, no buttons) and BarC (`Align = 0`, 3000 wide, 660 high, two buttons). It was built three
times, in pixels, in a user scale of 100 by 50, and in twips, and read after Show on the guest's console.
`GetWindowRect` gave the real sizes.

| Read | Twips | Pixels | 100 by 50 | The window, in pixels |
|---|---|---|---|---|
| BarA `Left`, `Top`, `Width`, `Height` | 0, 660, 6000, 660 | 0, 44, 400, 44 | 0, 11, 100, 11 | 0, 44, 400, 44 |
| BarA `ButtonWidth`, `ButtonHeight` | 434.8347, 569.7638 | 28.98898, 37.98425 | 7.247244, 9.496063 | |
| BarA's second Button: `Left`, `Top`, `Width`, `Height` | 434.8347, 30.04725, 434.8347, 569.7638 | 28.98898, 2.00315, 28.98898, 37.98425 | 7.247244, 0.5007874, 7.247244, 9.496063 | |
| BarB `Width`, `Height` | 6000, 660 | 400, 44 | 100, 11 | 400, 44 |
| BarC `Width`, `Height` | 3000, 660 | 200, 44 | 50, 11 | **400**, 44 |

- **Every size is in the form's unit,** the bar's, the buttons' and each Button's alike. None is left in twips.
- **Changing the form's `ScaleMode` at run time changes what they all read,** to the values in the other columns.
- **Writes take the same unit:** `BarC.Width = 90` made the bar 90 pixels wide on the pixel form, 360 on the 100 by 50
  form and 6 on the twips form.
- **`Height = 60` on BarA, and `ButtonWidth = 100` with `ButtonHeight = 40`, raised nothing and changed nothing.**

**Two oddities:**
- **A placeholder's `Width` doesn't follow the scale.** `Buttons(2).Style = 4` then `Buttons(2).Width = 50` read back 50
  on every form, and still 50 after `ScaleMode` changed.
- **BarC's window was as wide as the form as loaded,** though its `Width` read the saved 3000 twips. Assigning `Width`
  put the two together.

**The IDE agreed with the EXE** on the pixel and user-scale forms in every row but one. BarB, with no buttons, read a
`ButtonHeight` of 21.99735 pixels in the EXE and 37.98476 in the IDE.

**Not measured:** a bar inside a PictureBox with its own scale; a bar on an MDI form.

### An empty bar on a form with a scale (2026-12-25, #7717, `/make`, native and p-code, SP6)

**The question.** A bar's sizes read in the form's unit, as measured above for one with buttons. Do an empty bar's `Left`, `Top`, `ButtonWidth` and `ButtonHeight`?

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB, 96 dpi. Two empty bars on top, `ButtonHeight` saved as 38 pixels, on a form
6000 by 3000 twips inside. These are the second bar's reads. Native and p-code logged the same lines.

| The form's scale | `Left`, `Top`, `Width`, `Height` | `ButtonWidth`, `ButtonHeight` |
|---|---|---|
| twips, `Style` 0 | 0, 660, 6000, 660 | 345.2604, 569.7643 |
| twips, `Style` 1 | 0, 600, 6000, 600 | 345.2604, 569.7643 |
| pixels, `Style` 0 | 0, 44, 400, 44 | 23.01783, 37.98476 |
| pixels, `Style` 1 | 0, 40, 400, 40 | 23.01783, 37.98476 |
| 100 by 50, `Style` 0 | 0, 11, 100, 11 | 5.754831, 9.496564 |
| 100 by 50, `Style` 1 | 0, 10, 100, 10 | 5.754831, 9.496564 |

- **All six are in the form's unit,** as for a bar with buttons. After `ScaleMode = 1` at run time they read the twips rows.

### After a placeholder, and on a scale with an origin or a negative size (2026-12-22, #7717, `/make`, native and p-code, and IDE, SP6)

**The question.** The section above left the place of a Button that comes after a placeholder, a placeholder's saved
width, and a scale whose origin isn't 0 or whose size is negative.

**The probe.** A bar of `Align = 0` with "One", a placeholder saved with `Object.Width = 900`, and "Two", on a form 7500
by 3000 twips, run on the Win10 guest's console on 2026-12-22 (hexide-docs), as native code, as p-code and in the VB6
IDE. The user scales are 100 by 50: one with `ScaleLeft = 10` and `ScaleTop = 20`, one with `ScaleTop = 50` and
`ScaleHeight = -50`, and one with `ScaleLeft = 100` and `ScaleWidth = -100`.

| Read | twips | pixels | origin 10, 20 | negative height | negative width |
|---|---|---|---|---|---|
| the bar: `Left`, `Top`, `Width`, `Height` | 60, 60, 6000, 660 | 4, 4, 400, 44 | 10.8, 21, 80, 11 | 0.8, 49, 80, 11 | 99.2, 1, 80, 11 |
| Button 1 | 0, 30.04725, 434.8347, 569.7638 | 0, 2.00315, 28.98898, 37.98425 | 0, 20.50079, 5.797796, 29.49606 | 0, 49.49921, 5.797796, 40.50394 | 0, 0.5007874, -5.797796, 9.496063 |
| the placeholder | 434.8347, 30.04725, 900, 569.7638 | 28.98898, 2.00315, 900, 37.98425 | 5.797796, 20.50079, 900, 29.49606 | 5.797796, 49.49921, 900, 40.50394 | -5.797796, 0.5007874, 900, 9.496063 |
| Button 3 | 1335.118, 30.04725, 434.8347, 569.7638 | 929.0079, 2.00315, 28.98898, 37.98425 | 895.801, 20.50079, 5.797796, 29.49606 | 905.8016, 49.49921, 5.797796, 40.50394 | -7.400315, 0.5007874, -5.797796, 9.496063 |
| Button 3's `Left`, after `Width = 60` on the placeholder | 494.9292 | 89.00788 | 55.80095 | 65.80157 | -45.80032 |

- **A placeholder's `Width` is in the form's unit, saved or assigned.** 900 is 900 pixels on the pixel form, and Button
  3 comes after them.
- **`Top` and `Height` are both converted as a *place*,** so the origin counts in each: with `ScaleTop = 20` a Button's
  `Height` reads 29.49606, which is 9.496063 and 20.
- **`Left` and `Width` aren't.** With `ScaleLeft = 10`, Button 1 still reads 0, and a `Width` is the plain size.
- **A placeholder's `Width` is read as a place too:** at `ScaleLeft = 10`, 60 takes up 50.
- **On the negative width, 60 follows the same rule:** 60 - 100 is -40 units of -75 twips, so 3000 twips. **900 comes out
  negative,** and the placeholder then takes up 212 HIMETRIC, 8 pixels, a separator's width: Button 3 is at -7.400315.
  That last is worked out from the one row.

### One rule for a wrapped bar's rows, at more widths (2026-12-22, #7863, `/make`, native and p-code, SP6)

**The question.** [Where a wrapping bar breaks its
rows](#where-a-wrapping-bar-breaks-its-rows-and-its-height-2026-12-18-7356-make-native-and-p-code-sp6) and [A wrapping
bar whose separator or placeholder comes after a
break](#a-wrapping-bar-whose-separator-or-placeholder-comes-after-a-break-2026-12-22-7399-make-native-and-p-code-sp6)
measured 16 bars, nearly all at 120 pixels, and gave no rule for the Height. Do more bars and widths fit one?

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on
2026-12-22 (hexide-docs). The two builds logged the same lines. The buttons are those sections': A, 38 pixels; s, a
separator, 8; p, a placeholder, 40; d, a dropdown, 53. The bar has `Appearance = 1`, as VB6 saves it. Each client was
widened to 8000 twips and then narrowed. VB6 wouldn't take a client under 120 pixels.

| Buttons | Client, pixels | Rows: buttons, at `Top` | Height |
|---|---|---|---|
| A A A A A A A s | 120 | 1-3; 4-6 at 599.811; 7 at 1170.142; **8 alone at 1739.906, 74.83465 high** | 2940 |
| A A A A A A A A A s A | 120 | 1-3; 4-6 at 599.811; 7-9 at 1170.142; **10 alone at 1739.906, 74.83465 high**; 11 at 1814.74 | 2940 |
| A A A s p A | 120 | 1-4; **5 alone at 599.811, 390.0473 high**; 6 at 989.8583 | 1800 |
| A A A A s d | 120 | 1-3; 4 at 599.811; **5 alone at 1170.142, 74.83465 high**; 6 at 1244.976 | 2370 |
| A A A A s | 121 | 1-3; 4 at 599.811; **5 alone at 1170.142, 74.83465 high** | 2370 |
| A A A A s | 130 | 1-3; 4 at 599.811; **5 alone at 1170.142, 74.83465 high** | 2370 |
| A A A A s | 140 | 1-3; 4 at 599.811; **5 alone at 1170.142, 74.83465 high** | 2370 |
| A A A A s | 170 | one row | 660 |
| A A A s | 121 | one row | 660 |
| A A A s | 130 | one row | 660 |
| A A A s | 120 | one row | 660 |
| A A A p | 120 | one row | 660 |
| A A A p | 140 | one row | 660 |
| A A A p | 170 | one row | 660 |
| A A s | 120 | one row | 660 |
| A s A A A s A | 121 | 1; **2 alone at 599.811, 74.83465 high**; 3-5 at 675.2126; **6 alone at 1244.976, 74.83465 high**; 7 at 1319.811 | 2940 |
| A s A A A s A | 120 | 1; **2 alone at 599.811, 74.83465 high**; 3-5 at 675.2126; **6 alone at 1244.976, 74.83465 high**; 7 at 1319.811 | 2940 |
| A A A A s A | 140 | 1-3; 4 at 599.811; **5 alone at 1170.142, 74.83465 high**; 6 at 1244.976 | 2370 |
| A A A A s A | 160 | 1-4; **5 alone at 599.811, 74.83465 high**; 6 at 675.2126 | 1800 |
| A A A A s A | 180 | 1-4; **5 alone at 599.811, 74.83465 high**; 6 at 675.2126 | 1800 |
| A A A A p | 140 | 1-3; 4 at 599.811; **5 alone at 1170.142, 390.0473 high** | 2370 |
| A A A A p | 170 | one row | 660 |
| A A A A p | 200 | one row | 660 |
| A A A A A A s | 160 | 1-4; 5-6 at 599.811; **7 alone at 1170.142, 74.83465 high** | 2370 |
| A A A A A A s | 200 | 1-5; 6 at 599.811; **7 alone at 1170.142, 74.83465 high** | 2370 |
| A A A A A A A A s | 160 | 1-4; 5-8 at 599.811; **9 alone at 1170.142, 74.83465 high** | 2370 |

**One rule gives every row above, and all 15 wrapping bars of those two sections, Heights included** (checked by a
script):
1. **Fill the row from the left. Only a button or a dropdown can overflow it.** A separator or a placeholder that runs
past the edge stays in the row.
2. **When one overflows, look back in its row for the last separator or placeholder** that isn't the row's first item.
If there is one, the row ends before it, it takes a row of its own, and the next row starts after it.
3. **If there's none, the row ends before the button that overflowed.** The next separator or placeholder then takes a
row of its own wherever it comes, even where it fits, and that happens once.
4. **The Height is 38 pixels a row, plus 6,** with a separator's or placeholder's own row counted as a full one, and one
more row when the bar ends on such a row. Its own row is drawn 5 pixels high for a separator and 26 for a placeholder.

**This explains two things those sections left open.** w7's separator went to a row of its own because of rule 3, and
its bar's extra row is rule 4. w13's last separator stayed because of rule 1.

**Not measured:** a placeholder of another width; a break row's height with buttons of another height; a flat bar, and
captions to the right; a wrap at load; two separators together after a break past the second row; any scaling but 96
dpi.

### A Toolbar inside a Frame or a PictureBox (2026-12-25, #7859, `/make`, native and p-code, SP6)

**The question.** Where does a Toolbar saved inside a Frame or a PictureBox stand, for each `Align`? Does it follow its container's size, and does it work while the container is disabled?

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB, 96 dpi, MSCOMCTL.OCX 6.01.9782. Five Frames and five PictureBoxes, each
2200 by 1500 twips and each holding one Toolbar saved 1500 by 420, with `Align` 0 to 4 in the file: at 300, 200 for `Align` 0, and at 0, 0 for the rest. `Form_Load` added two captioned buttons to each. The clicks
were real. Native and p-code logged the same lines.

| Saved `Align` | `Align` read | Left, Top | Width × Height | After the container was made 300 narrower and 200 shorter |
|---|---|---|---|---|
| 0 | 0 | 300, 195 | 1500 × 630 | the same |
| 1, 2, 3 or 4 | **0** | 0, 0 | 1500 × 630 | the same |

- **A Toolbar in a container has no alignment.** `Align` reads 0 whatever the file says, and the bar keeps its saved place and width. Setting it to 0, 1, 2, 3 or 4 at run time raised no error,
  left it 0 and moved nothing.
- **A Frame and a PictureBox do the same,** in every row.
- **Its height still comes from its buttons:** 630 with captions, not the saved 420.
- **It loads and works.** A click on button 1 raised `ButtonClick` in both containers.
- **With the container disabled, a click raises nothing, and the bar's own `Enabled` reads False.**
- **A MonthView (2700 by 2370) and an ImageCombo (1200 by 330) load in a Frame and in a PictureBox too,** at their saved place and size. Both kept them when the
  container was made 1000 narrower, and read `Enabled` False while it was disabled.

**More containers, more buttons and the keyboard,** measured later the same day by the same probe. Each bar was 1500 twips wide, the UserControl's 1200, with six buttons 345 wide added at run time:

| Container | Six buttons | The bar then made two thirds as wide |
|---|---|---|
| a Frame | two rows, 1500 × 720 | three rows, 1005 × 1050 |
| a Frame, `Wrappable` False | one row, 1500 × 390, the last ones cut off | one row, 1000 × 390 |
| a PictureBox in pixels | two rows, 100 × 48, and `Left`, `Top` in pixels | three rows, 67 × 70 |
| a UserControl with `ControlContainer` | two rows, 1200 × 720 | three rows, 795 × 1050 |
| an SSTab's page | two rows, 1500 × 720 | three rows, 1005 × 1050 |

- **It wraps to its own width, and its height follows its rows,** in all of them. `Align` read 0 in each, and `Align = 2` changed nothing.
- **On an SSTab,** a bar on the page that isn't showing has 75000 taken off its `Left`, as any control there does.
- **A Toolbar takes no focus and has no keys,** in a Frame or on the form: `SetFocus` is 438, Tab passes it by, and Alt with the letter after `&` in a button's caption raised no `ButtonClick`. So a disabled container has nothing to stop there.

**Not measured:** the keys of a MonthView and an ImageCombo in a disabled container.

**In HexIDE,** by #7859, run on main at `d45c44734` on 2026-12-22: a Toolbar in either container stops the form from loading.
