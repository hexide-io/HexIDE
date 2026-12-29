## A table row of a RichTextBox has at most 32 cells (2026-12-29, `/make`, native and p-code, SP6)

**The question.** VB6's RichTextBox has no table of its own: a cell shows as its text and a tab, a row's end as a line's end. The rich edit control's header file gives 63 as the most cells in a row (`MAX_TABLE_CELLS`). What does VB6 show for a row with more?

**The probe.** First 295 texts, each given to `TextRTF` on a loaded form, 12 of them to `SelRTF` or `LoadFile` instead, and 5 on a shown form. `Text`, its length and the number of tabs were logged, and for 27 texts the words that `TextRTF` gives back. The RTF was put together by a function: `n` times `\cellx`, then `\pard\intbl`, then a letter and `\cell` for each cell, then `\row`. Rows of 1 to 2,000 cells, with a letter in each, with none, and with cells that are only named. Then 11,137 short texts, most of them put together at random from `\trowd`, `\cellx`, `\cell`, `\row`, `\tab`, `\par`, `\line`, `\pard`, `\intbl`, letters and groups. Native and p-code gave the same in all of them.

### The obvious guess was 63, and it's 32

`~` is a tab and `¶` a line's end.

| Cells, a letter in each | Tabs | `Len(Text)` | `Text` |
|---|---|---|---|
| 31 | 31 | 64 | `a~b~` … `e~¶` |
| **32** | 32 | 66 | `a~b~` … `e~f~¶` |
| **33** | 32 | 67 | `a~b~` … `e~f~g¶` |
| 34 | 32 | 68 | … `f~gh¶` |
| 63 | 32 | 97 | the letters from the 33rd on stand together, without tabs |
| 64 | 32 | 98 | the same |
| 200 | 32 | 234 | the same |
| 2,000 | 32 | 2,034 | the same |

| Cells without a text | Tabs | `Len(Text)` |
|---|---|---|
| 31, each with its `\cell` | 31 | 33 |
| 32 to 2,000, each with its `\cell` | 32 | 34 |
| 32 to 2,000, named by `\cellx` only, then `\row` | 32 | 34 |

There's no error at any size, and no letter is lost. `TextRTF` gives back 32 `\cellx` and 32 `\cell` for every row of 32 or more. The cells' widths make no difference (0, 1, 100, 1,000 and 30,000 twips apart), nor does what stands before the row or behind it: a row of 3 after one of 200 has its 3 cells.

### The rule: `\cell` counts against what's named so far

- **A row has as many cells as `\cellx` has named, and at most 32.** A `\cell` beyond that writes nothing. Its text stays, and runs on.
- **`\row` fills the row up to that number and ends the line.**
- **What counts is what's named when the `\cell` or the `\row` comes,** so a `\cellx` in the middle still adds a cell, and a second `\trowd` starts the naming anew. Word 97 and later write the row's description a second time before `\row`.

| `\trowd`, then | `Text` |
|---|---|
| `\cellx1\cellx2\pard\intbl a\cell b\cell c\cell\row` | `a~b~c¶` |
| `\cellx1\cellx2\pard\intbl a\cell b\cell\cell\cell\row` | `a~b~¶` |
| `\cellx1\cellx2\pard\intbl a\cell b\cell\cellx3\row` | `a~b~~¶` |
| `\cellx1\pard\intbl a\cell\cellx2 b\cell\row` | `a~b~¶` |
| `\pard\intbl a\cell\cellx1 b\cell\row` | `ab~¶` |
| `\cellx1\cellx2\pard\intbl a\cell b\cell` `\trowd\cellx1\cellx2\cellx3 c\cell\row` | `a~b~c~¶` |
| `\cellx1\cellx2\cellx3\pard\intbl a\cell b\cell` `\trowd\cellx1\cellx2 c\cell\row` | `a~b~c¶` |
| `\cellx1\cellx2\cellx3\pard\intbl a\cell b\cell c\cell` `\trowd\cellx1\cellx2\row` | `a~b~c~¶` |

- **With no cell named, `\cell` writes nothing and `\row` is an ordinary `\par`.** `\trowd\pard\intbl a\cell b\cell\row c` is `ab¶c`. At the end of the text it's dropped, as the last `\par` is: `a\par` is `a`, `a\par\par` is `a¶`, and `\trowd\pard\intbl a\row\row` is `a¶` too.

### A row without a `\trowd` of its own

It has the cells of the row before. After a row of 2, `\pard\intbl c\cell d\cell e\cell\row` is `c~d~e¶`. A `\cellx` in such a row is odd: the next `\cell` drops it.

| After a row of 3 cells | Its cells |
|---|---|
| `b\cellx9\cell\row` | **3** |
| `b\cellx9\row` | 4 |
| `b\cell\cellx9\row` | 4 |
| `\trowd b\cellx9\cell\row` | 1 |
| `\pard\par\pard\intbl b\cellx9\cell\row` | 3, though a line stands between |

Only a row that ended in a table counts as the row before. `\trowd\cellx1\cellx2\pard\intbl a\cell b\cell` `{\pard\row}` `\cellx9\cellx10\cell a\row` is `a~b~¶~a~~~¶`: the second row has all 4 cells, since the first ended behind a `\pard`. (discriminating: were it the row before, the second had 2.)

### The whole of it

A model of these few rules agrees with VB6 on 11,194 texts, 2,400 of them random ones that were asked after the model was written. (One of the 2,400 differed then, and led to the last rule.) It remembers how many cells are **named**, how many tabs this row has **written**, how many cells the row **before** had, and for each group whether it's in a table and whether its rows end as rows.

| Word | What it does |
|---|---|
| `\trowd` | named and before are 0 |
| `\cellx` | one more named |
| `\intbl`, `\pard` | in a table and rows end as rows; neither |
| `\cell`, in a table | if named and before are both above 0, named becomes before; then a tab, if fewer are written than named and than 32 |
| `\cell`, outside | nothing |
| `\row` | tabs up to what's named, at most 32, and a line's end; written is 0; where rows end as rows, before becomes named; with none named, rows no longer end as rows |
| `\par`, `\line`, `\page`, in a table | a space |
| the same, outside | a line's end, and named is 0; written and before stay |

**A text's last line end is dropped, unless it's a row's own:** a cell is named, and rows end as rows. So `\trowd\cellx1\cellx2\pard\intbl a\cell b\cell\row` ends in `¶`, and with `\pard` before the `\row` it doesn't. `\trowd\pard\intbl a\row b\cellx1\row` is `a¶b~`, and with a new `\intbl` before the `b` it's `a¶b~¶`. A row whose line has no tab at all ends as an ordinary line too, but that rests on one text.

### In a cell, `\tab` is a space

| Text | `Text` |
|---|---|
| `\trowd\cellx1\cellx2\pard\intbl a\tab b\cell c\cell\row` | `a b~c~¶` |
| the same with `\par`, `\line` or `\page` for `\tab` | `a b~c~¶` |
| the same with `\'09` or `\u9 ?` for `\tab` | `a~b~c~¶` |
| `\pard\intbl a\tab b` and `\pard\intbl a\par b`, without any `\trowd` | `a b` |
| `\trowd\cellx1\cellx2\pard a\tab b`, without `\intbl` | `a~b` |
| `\trowd\cellx1\cellx2\pard a\par b`, without `\intbl` | `a¶b` |

So it's `\intbl` that does it, and not the row. A tab written as `\'09` can't be told from a cell's end in `Text`.

### Thousands of rows

A `\row` that follows another gives the same row again, so a short text makes a long one. VB6 reads it whole, and the time goes up in step with the length:

| Rows of 32 empty cells, named once | RTF, letters | `Len(Text)` | Time, p-code |
|---|---|---|---|
| 1,000 | 4,347 | 34,003 | 0.06 s |
| 5,000 | 20,347 | 170,003 | 0.25 s |
| 20,000 | 80,347 | 680,003 | 1.17 s |

(`Len(Text)` has the word `end` behind the last row.) With 64 cells named the texts are the same, and with every cell written out, 10.5 million letters of RTF, 20,000 rows took 1.5 s.

**Not measured:** how a row of more than 32 cells is drawn, and other versions of Windows than the Windows 10 the programs ran on.
