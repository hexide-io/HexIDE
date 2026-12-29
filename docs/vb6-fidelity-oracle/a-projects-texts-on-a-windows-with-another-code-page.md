## A project's texts on a Windows with another code page (2026-12-26, native, p-code and the IDE, SP6)

**The question.** VB6 writes a form's texts in the ANSI code page of the machine that saves it, and no file says which one that was. What does VB6 read when a form saved on a Western Windows is opened on a Japanese, Chinese or Hebrew one, and what does it save? The [companion-file page](a-caption-tag-tooltiptext-or-combobox-text-in-the-frx.md) left it open (#7589).

**The probe.** Sixteen texts as bytes, each in five places: a caption quoted in the `.frm`, a caption in a `$` record of the `.frx`, a multi-line TextBox's record, an item of a ListBox's `List` record, and a string literal in a module. The same files were built and run with Windows set to 1252, 932, 936 and 1255, system and user locale alike, and every text was logged as `AscW` code points.

**The bytes as each Windows reads them:**

| Bytes | 1252 | 932, Japanese | 936, Chinese | 1255, Hebrew |
|---|---|---|---|---|
| `43 61 66 E9` | `Café` | `Caf`; `Caf・` in a list or in code | `Caf`; `Caf?` in a list or in code | `Cafי` |
| `E9 74 E9 20 78` | `été x` | `騁・x` | `閠?x` | `יtי x` |
| `4D FC 6E 63 68 65 6E` | `München` | `M・chen` | `M黱chen` | `M[U+F895]nchen` |
| `93 61 94` | `“a”` | `殿`; `殿・` in a list or in code | `揳`; `揳?` in a list or in code | `“a”` |
| `61 96 62` | `a–b` | `a肪` | `a朾` | `a–b` |
| `A9 20 31 39 39 39` | `© 1999` | `ｩ 1999` | `?1999` | `© 1999` |
| `C4 D6 DC` | `ÄÖÜ` | `ﾄﾖﾜ` | `闹`; `闹?` in a list or in code | `ִײ[U+F890]` |
| `53 74 72 61 DF 65` | `Straße` | `Straﾟe` | `Stra遝` | `Stra[U+F893]e` |
| `80 20 35` | `€ 5` | `[U+0080] 5` | `€ 5` | `€ 5` |
| `82 A0 82 A2` | `‚[U+00A0]‚¢` | `あい` | `偁偄` | `‚[U+00A0]‚¢` |
| `F9 EC E5 ED` | `ùìåí` | `[U+E747]褊` | `[U+E2DD]屙` | `שלום` |

- **VB6 decodes every text with the running machine's code page.** There's no message, at load, in `/make` or at run time.
- **A byte that starts a two-byte character takes the next one with it,** a letter included: `a–b` becomes `a肪` and `Straße` `Stra遝`.
- **If the pair is no character** it's one replacement: `・` (U+30FB) on 932 and `?` on 936. The next character is gone.
- **At the end of a text,** where such a byte has no partner, two rules hold. Captions and TextBoxes drop it: `Caf`. A list's item and a literal in code show the replacement: `Caf・`. (discriminating: the first and fourth rows.)

**In code the same byte takes the closing quote with it.** `s = "Café"   ' Café` on 932 has no closing quote for VB6. The IDE showed that line in red. In two other lines, ending in 94 and 81, the literal and the comment became one string, and the save added a quote at the line's end.

### What the IDE saves

The form was opened on 932, shown with Shift+F7 and saved with Ctrl+S, without a change. **VB6 wrote what it had read, so the original bytes are lost:**

| Before | Caption or TextBox after | List item after |
|---|---|---|
| `43 61 66 E9`, `Café` at 1252 | `43 61 66` | `43 61 66 81 45` |
| `E9 74 E9 20 78`, `été x` at 1252 | `E9 74 81 45 78` | `E9 74 81 45 78` |
| `4D FC 6E 63 68 65 6E`, `München` at 1252 | `4D 81 45 63 68 65 6E` | `4D 81 45 63 68 65 6E` |
| `93 61 94`, `“a”` at 1252 | `93 61` | `93 61 81 45` |

- `81 45` is `・`. Back on a Western Windows it reads as U+0081 and `E`, so `München` comes home as `M`, U+0081, `Echen`.
- **Texts whose bytes are all valid on 932 came back the same,** though they'd shown as other characters: `C4 D6 DC` and `53 74 72 61 DF 65`, for example.
- No message came on opening or on saving.

### A caption that starts with `ÿ`

**`Caption = "ÿ"` in a form's file reads as an empty text, on every code page, 1252 included.** So do `"ÿa"` and `"ÿÿ"`, on a form and on a CommandButton, quoted or from a `$` record. The IDE's save then leaves the Caption line out.
- `"aÿ"`, `" ÿ"` and `"þ"` read as they stand.
- Tag, ToolTipText and a TextBox's Text keep the `ÿ`, and so does a caption set in code.

(scope: identifiers and comments weren't tried, except for the comments above. Nor were fonts' names, menus, and a text that VB6 moves to the `.frx` when saving.)

### A program made on one Windows and run on another (2026-12-28)

One project, its files in the bytes of 1252 with `Größe` (`47 72 F6 DF 65`) in every place, was made on 1252, 932 and 1251, and the programs were run on the others. p-code; the texts were logged as `AscW`.

| Where `Größe` stands | made on 1252, run on 932 | made on 1252, run on 1251 | made on 932, run on 1252 |
|---|---|---|---|
| Caption of a form, Label, button, Frame, CheckBox and menu; ToolTipText; TextBox; ComboBox; List; `App.Title` | `Gr[U+E506]e` | `GrцЯe` | **`Größe`** |
| **Tag, of a form and of a control** | **`Größe`** | **`Größe`** | `Gr[U+E506]e` |
| **a literal and a Const in the code** | **`Größe`** | **`Größe`** | `Gr[U+E506]e` |
| `Chr$(246)` | `・` | `ц` | `ö` |
| `Label1.Caption = "Größe"` in code, read back | `Grose` | `Gro?e` | `Gr?e` |
| `"Größe" = Label1.Caption`, both from the files | False | False | False |

- **Texts of controls travel as bytes, and the machine that runs the program decodes them.** A literal, a Const and a Tag were decoded when the program was made, and stay what they were then.
- So a program made on a Western Windows shows its captions wrong on a Russian one, and its literals compare as if nothing had happened.
- **A property set in code goes through the running machine's code page:** a letter that isn't in it becomes the nearest one or `?`.
- Made and run on the same Windows, the literal and the caption are equal, whatever the code page: `Gr[U+E506]e` on both sides on 932.
- One difference on the way back: `Café €5 “x” – ü` as a List item came back from 932 as bytes that 932 had already replaced, `Caf`, U+0081, `E` and so on. As a caption it came back whole.
