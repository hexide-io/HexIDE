## Which values the common controls take (2026-12-25, #8913, `/make`, native and p-code, SP6)

**The question.** A program writes `it.SubItems(1) = 12.5`, `node.Text = rs!Count` or `ListItems.Add , , True`. What does the control make of a
value that isn't of the member's own type?

**The probe:**
- **The software:** VB6 SP6 (6.00.9782) in the Win10 guest's console session, with the locale en-GB. Built with `/make`, native code and
  p-code. Every line of the two was the same, except for the time of day in DTPicker's.
- **The values:** up to 41 for each member. An Integer, Long, Single, Double, Currency, Byte and Decimal, a date, a time, both Booleans,
  `Null`, `Empty`, `CVErr(5)`, an argument left out, an array, texts with and without a number in them, `Nothing`, a TextBox, a `Collection`,
  and an object of a class with and without a default member.
- **The places:** 48 of a ListView, and 210 of a TreeView, Toolbar, StatusBar, TabStrip, ImageList, ImageCombo, SSTab, MSFlexGrid, Slider,
  ProgressBar, UpDown, MaskEdBox, RichTextBox and DTPicker. The ListView's and the others' first 59 ran early and late bound, the rest early bound.
- **Each value met a fresh form or a fresh item.**

**The answer: one set of rules holds for nearly all of them,** and it depends on whether the value is given to a property or to an argument.

### A property takes what a variable of its type takes

| The property is | Takes | Raises |
|---|---|---|
| a String (`Text`, `Caption`, `Key`, `ToolTipText`, `SubItems(1)`, `PathSeparator`, a grid's `TextMatrix`) | every number, date and Boolean, as `CStr` writes it: `True` is `"True"`. `Empty` is `""` | 94 for `Null`, 91 for `Nothing`, 13 for an Error or an array |
| a Boolean (`Checked`, `Selected`, `Expanded`, `Bold`, `Enabled`, `GridLines`) | every number and date: anything but 0 is True, 0.1 too. `"True"`, `"tRuE"`, `"5"`, `"&HFF"` | the same, and 13 for `"text"` and `""` |
| an enum or a Long (`View`, `SortOrder`, `Alignment`, `Style`, `Value`, `Rows`) | a number rounded to even: 1.5 and 2.5 are 2. `" 5 "`, `"2.5"` and `"&HFF"` too | the same, 380 outside its range, 6 past a Long |
| an Integer (`SortKey`, `Position`, SSTab's `Tab`, `Indentation` of an ImageCombo) | the same | 6 past an Integer |
| a Single (a ProgressBar's `Value`, `Width`, `Indentation`) | the same with its fraction | 380 below 0 |
| a colour (`ForeColor`, `BackColor`, `CellBackColor`) | the same, so `Empty` is black | 380 for `True` and -3, which are no colours |

- **An object with a default member gives that.** A TextBox gives its text, and an object of a class its default member's value.
- **An object without one** raises 438, and a `Collection` 450. An argument left out, held in a Variant, raises 13.
- **Late bound,** some numbers are others:
  - `Null`, an object without a default member and a `Collection` raise 13, and an argument left out 449.
  - `Nothing` raises 13 in an item's or a node's property, 438 in one of the control's own, and 451 in one with an index, such as `TextMatrix(1, 1)`.
  - `ForeColor = -3` raises 6.

### An argument is converted by the control

This holds for `Add`, `Item` and `Remove`, and for `FindItem`'s optional arguments. All of these are Variants. `FindItem`'s first is a String, and takes what a property takes.

| The argument is | Takes | Raises |
|---|---|---|
| a text | the same as a property, but **`True` is `"-1"` and `False` is `"0"`** | 13 for `Null`, `Nothing`, an Error, an array and an object without a default member |
| a number, such as a button's `Style`, a node's `Relationship` or an item's place in `Add` | the same as a property. A string with a number in it is that number | 13 for anything that isn't a number and for 1E+20, 380 outside its range, **35600** for a place |
| a key in `Add` | a text that is no number. `""` is none | **35603** for every number, date, Boolean and `Empty`, and 35602 for one that's there |
| an index in `Item` and `Remove` | a number, a date or a Boolean as a place, rounded to even. **A string is always a key,** `"2"` too | below |

**An index that finds nothing:**

| Error | For |
|---|---|
| 35600, "Index out of bounds" | a number, date or Boolean with no entry at that place |
| 35601, "Element not found" | a string that is no entry's key, `Empty`, and an Error |
| 35603, "Invalid key" | `""`, `Null`, `Nothing`, any object, an array, an argument left out, and 1E+20 |

These answers were the same for ListItems, ColumnHeaders, ListSubItems, Nodes, Buttons, Panels, Tabs, ListImages and ComboItems. Of ButtonMenus only the place in
`Add` was asked, and it's the same.

- **Which text is a number,** and so no key: `"5"`, `" 5"`, `"-5"`, `"1.5"`, `"&H5"`, `"1e3"` and `"007"`. These are keys: `"5a"`, `"12/1"`, `"True"`, `" "`,
  and `1E+20`, which fits no Long.
- **Keys tell capitals from small letters.** `"ABC"` can be added beside `"abc"`, and `ListItems("Abc")` raises 35601. We had taken them for the
  same, as a `Collection` has it.
- **A node's place in `Nodes.Add`** may be left out or `Null`, and the node is a root then. An object that is no node raises 35610, and `Empty` 35601.
- **`ColumnHeaders.Add` raises nothing for a text it can't use:** the column's `Text` is `""` for `Null`, an Error, an array and an object.

### What doesn't follow the rules

- **A text with `Chr(0)` in it** is cut there in everything the control shows: `Text`, `Caption`, `SimpleText`, `PathSeparator`, a cell. A `Key`, a
  `Tag`, a RichTextBox's `Text` and a ListItem's or ListSubItem's `ToolTipText` keep all of it. A Button's, Panel's and Tab's `ToolTipText` don't.
- **A RichTextBox's `Sel` properties for fonts, colours and paragraphs** raise 380 for everything they can't use, and `SelFontName = True` is `"-1"`. Late bound, `SelBold = Null` makes the
  text bold. `SelColor = -3` gives 0, and a `SelFontSize` of 0 or less changes nothing.
- **A Slider's `Value`** outside its range goes to the nearer end, with no error.
- **`Tab.Selected` and `ComboItem.Selected`** select for 0 and `False`, too, and a selected ComboItem stays selected.
- **A MaskEdBox's `PromptChar`** takes only what is one character long as a text: 5 is `"5"`, and 42, `True` and `Empty` raise 380. `SelStart = 42` goes to the end of six
  characters, and 100000 raises 380.
- **MSFlexGrid has its own errors:** 30009 for a row outside the grid, 30006 for 100000 rows, 30005 for an alignment outside 0 to 9, 30014 for a width under -1, and
  30016 for too many fixed rows. `Col` and `Cols` have 30010 where `Row` and `Rows` have 30009. `AddItem`'s index raises 380 for everything that is no number, and 30001 for 0.
- **MSFlexGrid's `CellFontSize`** is rounded to steps of 0.75, and 0 gives back the grid's own size, as `CellFontName = ""` does the grid's own font.
- **The `Indentation` of an ImageCombo and its items** goes from 0 to 100. 101 raises 380, in `Add` too.
- **An ImageCombo's `Text` set in code** leaves no item selected, not even one that has the same text.
- **A removed ComboItem** raises 35605 in every member asked but `Tag`, which still reads what it had, `""` where nothing was put in.
- **These can only be read while the program runs,** and every value raises 383: `ShowTips` of a Toolbar and a TabStrip, `HotTracking` of a TabStrip, and a MaskEdBox's `HideSelection`.
- **A Toolbar's `ButtonWidth` and `ButtonHeight`** take every number, and stay what the buttons need.
- **DTPicker's `Value` is a Variant** that the control turns into a date itself: -3 is 27/12/1899, and `"2.5"` 02:05. `"5"`, `"text"` and `""` raise 380.
- **A TreeView's `Indentation`, a Panel's and a column's `Width`** are kept in whole hundredths of a millimetre, so 42 reads back as 41.95276. A TreeView's goes up to 786774944 twips, and
  380 follows. 1E+10 reads back as 7.994072E+08, a number run over. 36, 108, 180, 252, 396, 468 and 540 twips lie half-way between two of them. They were rounded down, and 324 and 612 up. The rule was
  found a day later: [How a length in twips is rounded](#how-a-length-in-twips-is-rounded-2026-12-26-8913-make-native-and-p-code-sp6).

**In HexIDE** at `aac00a0f7`, most of these members took values of their own type only, and any other ended the program. #8913 has the list.

## The Tag of a node, a button, a panel and the like (2026-12-25, #8913, `/make`, native and p-code, SP6)

**The question.** `Tag` is a Variant in each of these objects. What does it keep, and how long does an object live in it?

**The answer** was the same for a Node, Button, Panel, Tab, ListImage, ComboItem, ListItem, ColumnHeader and ListSubItem. A ButtonMenu differs in one point.

- **A new one is `""`,** a String.
- **`x.Tag = value` keeps the value and its type:** `Null`, an Error and an array too. `Empty` and an argument left out become `""`.
- **`x.Tag = object`** keeps what the object's default member gives: a TextBox's text, a font's name, a picture's handle (a Long), another node's `Text`. Without a
  default member it raises 438, for a form, a control such as a StatusBar, and a `Collection` alike. `Nothing` raises 91.
- **`Set x.Tag = object` keeps the object:** a control, a form, a font, a picture, a `Collection`, an object of a class, `Nothing`, and also another control and its items.
  - **The control it belongs to, its collections, and any item in them, itself included, raise 35700,** "Circular object referencing is not allowed". The `Tag` stays as it
    was. So a ListItem's `Tag` refuses the ColumnHeaders and the ListSubItems of its ListView, too, and a Button's its own ButtonMenus.
    This was the same text for all nine.
  - **A ButtonMenu's `Tag` takes no object,** `Nothing` neither: `Set` raises 424, and 438 through an Object variable.
  - `Set x.Tag = 5` raises 424.
- **An object lives as long as the `Tag` holds it.** Its `Class_Terminate` runs at `x.Tag = 5`, at `Remove`, at `Clear` and when the form unloads, before the next statement. Nothing else held the
  item here: [a held one keeps its Tag](#a-tag-is-a-variant-and-it-goes-with-the-item-not-with-the-control-2026-12-26-8913-make-native-and-p-code-sp6).

### A Tag is a Variant, and it goes with the item, not with the control (2026-12-26, #8913, `/make`, native and p-code, SP6)

**The question.** What does `x.Tag = 5` give when it's compared and calculated with? Does the Tag have an array itself, or a copy? And what becomes of a Tag, and of an object in it, when its item is
removed while the program still holds it?

**The probe:** 695 questions in one program, on the same ten kinds of items. Both builds gave the same 1,001 lines. An object writes a line as it ends, and each step writes one after it.

**It's a Variant, early and late bound alike:**

| After | Expression | VB6 |
|---|---|---|
| `x.Tag = 5` | `x.Tag > "10"`, `x.Tag = ""`, `x.Tag = "5"` | True, False, True: compared as text |
| the same, and from an Integer variable | `x.Tag * 10000`, `x.Tag + 32767` | 50000 and 32772, Longs |
| | `x.Tag + "1"`, `x.Tag & "1"`, `-x.Tag` | 6 (a Double), `"51"`, -5 (an Integer) |
| `x.Tag = "5"` | `x.Tag > 10`, `x.Tag + 1`, `x.Tag + "1"` | False, 6, `"51"` |
| `x.Tag = 1.5!` | `x.Tag * 1E+38!` | 1.5E+38, a Single |
| `Set x.Tag = c`, `c.Count` an Integer 5 | `x.Tag.Count * 7000` | 35000: late bound |

**An array is copied, in and out.** With `l(0) = 1: x.Tag = l: l(0) = 99`, the Tag still has 1. Changing what `v = x.Tag` gave doesn't change the Tag. `x.Tag(0)` reads an element. An object in
such an array ends when the Tag gets something else.

**An item that's gone keeps its Tag for as long as the program holds the item,** and the object in it lives as long:

| The program holds the item in `h`, and | Then `h.Tag` | The object in it ends |
|---|---|---|
| `Remove` | reads as before | at `Set h = Nothing`, or at the `End Sub` of the procedure whose variable `h` is |
| `Clear` | reads as before | the same |
| `Unload` of the form | reads as before | the same, also where `h` is a variable of a module |
| `Unload` of the ListView, an element of a control array | reads as before | the same |
| nobody holds the item | | in the same statement |

(discriminating: `Remove`; rules out "an object ends with its item's removal", which the first sitting's rows fit too, as nothing held the items there.)

- **A removed item's Tag can be changed,** by Let and by `Set`, but for a ComboItem's and a ColumnHeader's: 35605.
- **In a single-line `If`,** `If ok Then h.Tag = 5: W "next"`, the object ends before `W` runs.
- **A ButtonMenu** is like the rest, but for `Set`, which raises 424 with it here, too.

**What counts as holding it: everything that can hold an object.** A second probe of the same day took eight kinds (all but the ComboItem and the ButtonMenu), removed the item on the way and read `Tag` afterwards. Both
builds gave the same 295 lines, and the eight kinds the same answers:

| The item is removed | `Tag` still reads | The object in it ends |
|---|---|---|
| inside the Function that returns it, `Set h = Given()` | in the Function and in `h` | at `Set h = Nothing` |
| the same, `Given().Tag.X` with no variable | yes | with that statement |
| inside a Sub that has it ByVal, and nobody else holds it | in the Sub | as the Sub ends |
| the same, ByVal or ByRef, with `h` holding it | in the Sub and after it | at `Set h = Nothing` |
| while it's in a Collection | through the Collection | at the Collection's `Remove` |
| while it's in an array | through the element | at `Erase` |
| while it's in a Type's field that was copied since | through the copy | at `Set` of the copy's field to `Nothing` |
| while it's in a Variant's array | through the element | at `v = Empty` |

**At the program's end,** a removed item that a variable of a module or a Collection still holds lets go of the object in its Tag: `Class_Terminate` runs after `Main`'s last line. After an `End` it doesn't, as for any object.
With two objects left, one in such a Tag and one in another module's variable, the one made last ends first, wherever the variables are declared. (discriminating: the Tag's object made first, and its item in the
variable declared first; rules out "as the variables are declared", which would end it first. It ended second.)

**`FindItem` by Tag never comes back** when it meets an item whose Tag has no text: `Nothing`, `Null`, an Error, an array, or an object without a default member. The program went on using the processor
until it was ended, after 12 seconds. An item before the one it looks for is enough. Otherwise it compares texts: 1.5 is found by `"1.5"`, True by `"-1"` and not by `"True"`, a TextBox by its text.

**In HexIDE** at `f8b049c56` a Tag compared and calculated as an Integer, an array was shared, and an object in a removed Panel's Tag could outlive it. `FindItem` passes over an item without a text, as
nobody wants the program to hang.

### The key of a Panel, a Tab and a Button (2026-12-26, #8913, `/make`, native and p-code, SP6)

The three gave the same answer to all of these:

| The key | in `Add` | `x.Key = ` |
|---|---|---|
| `Null` | 13 | 94 |
| `Nothing` | 13 | 91 |
| `CVErr(5)`, `Array(1)` | 13 | 13 |
| `True`, a date | 35603 | taken, as `"True"` and `"24/12/2026"` |
| `Empty` | 35603 | `""` |
| 5, `"5"`, `"&H5"`, `"1e3"` | 35603 | 35603 |
| `""`, `"a"`, `" "`, 300 letters | taken | taken |

Another entry's key is 35602, and the same letters as capitals are taken.

### How a length in twips is rounded (2026-12-26, #8913, `/make`, native and p-code, SP6)

**The question.** A TreeView's `Indentation`, a Panel's and a column's `Width` are kept in whole hundredths of a millimetre. Which way does a value half-way between two go? "No rule we'd stand by", the
first sitting said, of nine of them.

**The answer: `CLng(CSng(twips / 0.5669291!))`.** The twips are divided by the Single nearest to 1440 / 2540, the quotient is kept as a Single, and that's rounded, a half to the even number. The rule gives VB6's answer
for all of these, in all three controls and both builds:
- `Indentation` for every whole number from 1 to 2400;
- a Panel's and a column's `Width` for every multiple of 36 up to 43200, half of which lie half-way.

| Twips | As a fraction | As a Single quotient | Kept |
|---|---|---|---|
| 36 | 63.5 | a little less | 63 |
| 180 | 317.5 | a little less | 317 |
| 324 | 571.5 | 571.5 | 572 |
| 684 | 1206.5 | 1206.5 | 1206 |

(discriminating: 324, 684; rules out "a half goes down", which gives 571, and "a half goes up", which gives 1207.)

**A Panel's largest `Width`.** 720 widths from 150000 to 1.135E+9, each 1.25% more than the last, gave seven stretches that are taken and seven that raise 380:

| Taken | 380 |
|---|---|
| up to 243499 (and to 245745, measured before) | from 246543 (245760) to 12650790 |
| 12808925 to 25365266 | 25682332 to 37746827 |
| 38218662 to 50858227 | 51493955 to 62816937 |
| 63602149 to 75683679 | 76629725 to 87850172 |
| 88948299 to 100713565 | 101972484 to 114035031 |
| 115460469 to 125950107 | 127524484 to 139110143 |
| 140849020 to 151748365 | 153645219 and up |

**The rule: the hundredths of a millimetre times 96 run over in 32 bits.** What's left, divided by 2540 and rounded, is the width in pixels, and 16384 of them or more raise 380. A negative number is taken. From 2^28 hundredths on, about 152.18 million twips, everything
raises 380. It gives VB6's answer for all 720, and for the twenty rows measured earlier for the StatusBar (#4882). (discriminating: 140849020 to 151748365; rules out the same rule without the 2^28, which would take 153645219 too.)

## Where a ListItem's colour comes from, and how wide a column may be (2026-12-25, #8913, `/make`, native and p-code, SP6)

- **Without a colour of its own, a ListItem has its list's,** and so has a ListSubItem. After `ListView1.ForeColor = vbRed` they read 255 at once, the ones that were
  there before too. An item given vbGreen before that stays green.
- **A sub-item takes nothing from its item:** in a blue item in a red list it's red.
- **A ListView whose form has no `ForeColor` line** starts with &H80000012, and its items read that.
- **A Node starts with `ForeColor` &H80000008 and `BackColor` &H80000005.** It takes any colour in both.
- **A column's `Width`** may be 491504 twips and not 491505, which is 32767 pixels: 380.

## An array given to a number or a String (2026-12-25, #8913, `/make`, native and p-code, SP6)

**The question.** A Variant holds an array, and the program assigns it to a number: `n = v`.

**The answer: 13, and `n` stays as it was.** So it is for a Byte, Integer, Long, Single, Double, Currency, Date, Boolean and String, and for `CLng(v)` and `CDec(v)`. The arrays were
`Array(1, 2)`, the empty `Array()`, `Array("5")` and a `Long()`.

HexIDE at `aac00a0f7` gave 0 for all the numbers and the Date, without an error.
