## The fonts a form names (2026-10-17, #1132, #1133)

**The probe.** A form with four Labels at Size 12, built native and run on the oracle guest's console session, and
screenshotted:
- "PMJKLN" in Wingdings, which the .frm records as Charset 2, SYMBOL_CHARSET;
- "abrtu" in Marlett, Charset 2;
- "Courier iiii" in Courier New;
- "Times iiii" in Times New Roman.

| Label | vb6.exe draws |
|---|---|
| Wingdings `PMJKLN` | a flag, a bomb, a smiling, a neutral and a frowning face, and a skull |
| Marlett `abrtu` | two ticks, a cross, an up arrow and a down arrow |
| Courier New | monospaced: each `i` takes a full cell |
| Times New Roman | serif |

So each font draws in its own family, and a symbol font's letters are its symbols. GDI does that by mapping each
character of a SYMBOL_CHARSET font into the font's private-use range: `P` is U+F050.

**In HexIDE:**
- **The family:** fixed (#1132). Every font used to draw in one sans serif, because the family was looked up only in the
  bundled collection, which holds no fonts. Now it is looked up among the installed fonts first.
- **The symbols:** the same as vb6.exe for both Labels, where the font is installed (#1133). A caption in a font whose
  Charset is 2 is drawn at U+F000 plus each character's ANSI byte, as GDI maps it, and still reads back as the letters
  the program wrote. That covers a Label and the captions of a CommandButton, CheckBox and OptionButton, in the
  designer and at run time. Not yet: a Frame's caption, list items, a TextBox's text, and `Print` on a form.
- **Two things stood in the way, neither of them VB6's.** Avalonia reads a symbol font's family name a byte at a time,
  so Wingdings came back as `\0W\0i\0n...` and never matched the name asked for. And Marlett, named with the fallback
  families after it, was passed over for the platform's default face, which has none of its glyphs, and drew boxes;
  named alone it resolves. So an installed family is now named alone.
- **On a machine without the font**, Charset 2 captions in Wingdings, Wingdings 2, Wingdings 3, Webdings and Marlett
  draw Unicode equivalents in the machine's fonts (#1133, decision recorded on 2026-11-14). The four Wingdings/Webdings
  tables use WG2 N4384 (UTC L2/12-368); Marlett uses the short table chosen in the issue. An unmapped byte, or an
  equivalent no installed font can draw, keeps the original letter. Caption/Text still read back the original text.

**Setting the font at run time.** A second probe, native and p-code agreeing: 18-point Labels changed in `Form_Load`,
read back, then shown and screenshotted.

| Probe | Logged | Drawn |
|---|---|---|
| Arial Label, read `FontName`, `TypeName`, `Font.Charset` | `Arial String 0` | |
| `FontName = "Wingdings"` on it | `Wingdings`, `Font.Name` Wingdings, **Charset 2** | the flag, the bomb and the face |
| Wingdings Label (Charset 2), `FontName = "Arial"` | `Arial`, **Charset 0** | `PMJ` |
| `FontName = "Wingdings"`, then `"Arial"` | `Arial`, Charset 0 | `PMJ` |
| `Font.Name = "Wingdings"` on an Arial Label | **`Arial`**, Charset 0, no error | `PMJ` |
| `FontName = "Wingdings"`, then `Font.Charset = 0` | **`Arial`**, Charset 0 | `PMJ` |
| `FontName = "NoSuchFont123"` | **380**, "Invalid property value"; FontName stays `Arial` | |
| `FontName = ""` | 380; FontName stays `Arial` | |

**Not reproduced on 2026-12-12 (#6816):** on the oracle VM and on a clone of it, `Font.Name = "Wingdings"` on an
Arial Label whose .frm sets Charset 0 read **Wingdings, Charset 2**, native and p-code. [a-fonts-name-assigned-at-run-time.md](a-fonts-name-assigned-at-run-time.md#name-on-a-font-whose-charset-came-from-the-frm-or-was-set-on-two-guests-2026-12-12-6816-run-6-make-native-and-p-code-sp6)
has those rows. What made the 10-17 run differ wasn't found, and the row above stands.

FontName picks the font's own charset, 2 for Wingdings and 0 for Arial. `Font.Name` doesn't. Wingdings at Charset 0
isn't Wingdings at all: GDI picks another face, and the name then reads back as that face. Two obvious guesses are
wrong here: that `Font.Name` and FontName are the same assignment, and that an assignment raising no error took
effect.

**Which names FontName takes.** A third probe set FontName on an Arial Label at 12 point to each name in turn, from
Arial each time, and read back FontName, `Font.Charset` and FontSize. Native and p-code agree.

| Names | Logged |
|---|---|
| MS Sans Serif, MS Serif | taken, Charset 0, Size 12 |
| System; Courier | taken, Charset 0, **Size 9.75** |
| Terminal | taken, **Charset 255**, Size 9 |
| Fixedsys | taken, Charset 0, Size 9 |
| Small Fonts | taken, Charset 0, Size 8.25 |
| Modern, Roman, Script | taken, **Charset 255** |
| MS Shell Dlg, MS Shell Dlg 2, Microsoft Sans Serif, Segoe UI, Tahoma, Courier New, MS Gothic | taken, Charset 0 |
| Helvetica, Times | taken, Charset 0, and read back as written |
| `arial`; `WINGDINGS` | read back **`Arial`**; **`Wingdings`**, Charset 2 |
| Webdings, Symbol, Marlett | taken, Charset 2 |
| `5`; `"  Arial  "` | 380; 380, with no trimming |
| Null | 94 |
| `FontBold = True`, then FontName | the bold stays |
| `Command1.FontName = "Wingdings"` | taken, Charset 2 |
| `Me.FontName = "Courier New"` | taken; a Label on the form keeps MS Sans Serif |

**More stock text faces (2026-11-18, #1370).** The same probe, on a Label in Arial 12 and on the form, from Arial 12
each time, built native and p-code. The guest is Windows 10 Enterprise LTSC (10.0.19044) with VB6 6.00.9782 and no Office.
Native and p-code agree on every row, and the Label and the form agree.

| Names | Logged |
|---|---|
| Arial Black, Lucida Console, Times New Roman, Verdana, Georgia, Comic Sans MS, Impact, Trebuchet MS, Palatino Linotype, Lucida Sans Unicode, Consolas, Calibri, Cambria, Segoe Print | taken, read back as written, Charset 0, Size 12 |
| Arial Narrow, Century Gothic | **380**; FontName stays Arial. Both come with Office, not Windows, and the guest has no Office |
| `NoSuchFont123` | 380 |

So "taken" here means installed on that machine: the two Office faces are the same kind of TrueType text face, and the
guest refused them only because it lacks them.

**The size is snapped to one a bitmap font has.** The 12 points became 9.75 under System and Courier, 9 under Terminal
and 8.25 under Small Fonts, and setting Arial back afterwards didn't restore them: every later row read 8.25. That is
why the Size column stops at Small Fonts. FontName returns the family's own spelling, except for the names Windows
substitutes, Helvetica and Times, which read back as written.

**In HexIDE (#1141):**
- FontName reads and sets on every control whose font HexIDE holds, and on the form, which leaves its controls'
  fonts alone. The charset comes with it: 2 for a symbol font, found by its glyphs being at U+F061 rather than at `a`;
  255 for the four OEM names above; otherwise 0. The size and weight stay. `""`, padding, `5` and a missing family are
  380, and Null is 94.
- **Which families count as the machine's** is a decision, because HexIDE runs where Windows' fonts mostly aren't. A
  family installed here by its exact name counts, and so does any text family from the tables above, drawn in a
  substitute where it isn't installed, as a form naming it at design time is. A symbol font has no substitute, since
  letters aren't its glyphs, so one that isn't installed is 380: VB6's own answer on a machine without it, which a
  program can trap. Wingdings by name is therefore 380 on Linux.
- **The 2026-11-18 faces joined the table (#1370).** Before then, a program setting one of them was 380 wherever the face
  wasn't installed, as on Linux and in the headless smoke worker. That's how WildEcstasy's `FontName = "Arial Black"`
  turned main's corpus smoke test red. The Office faces stay out, since vb6.exe on a stock Windows refuses them.
- Not modelled: the size snapping for a bitmap font. HexIDE can't read a size yet, so nothing reads wrong. FontSize,
  FontBold and the other font members are still 461.

### Every face Screen.Fonts lists, and the charset it sets (2026-12-14, #6968, SP6)

**Why it was measured.** A program in the corpus fills a sorted ComboBox from `Screen.Fonts` and sets a Label's
`FontName` to the choice. HexIDE raised 380 at that line, and VB6 runs it. hexide-res measured both probes below
on a Windows 10 Enterprise LTSC 2021 guest with only Windows' own fonts: VB6 6.00.9782 `/make`, MSVBVM60
6.00.9848. They're its own code, and output files are written to `<folder>`.

**Probe 1, every face, native.** A form with `Combo1`, Sorted, and `Label1`; its `Form_Load`:

```vb
Dim i As Integer, f As Integer, n As Integer
For i = 0 To Screen.FontCount - 1
    Combo1.AddItem Screen.Fonts(i)
    If Left(Screen.Fonts(i), 1) = "@" Then n = n + 1
Next
f = FreeFile
Open "<folder>\oracle.txt" For Output As #f
Print #f, "FontCount=" & Screen.FontCount & " ListCount=" & Combo1.ListCount & " at-fonts=" & n
Print #f, "default FontName=" & Label1.FontName
On Error Resume Next
Combo1.ListIndex = 5
Print #f, "ListIndex=5 err=" & Err.Number & " Text=" & Combo1.Text
Err.Clear
Label1.FontName = Combo1.Text
Print #f, "FontName=item5 err=" & Err.Number & " now=" & Label1.FontName
Err.Clear
Combo1.ListIndex = 0
Label1.FontName = Combo1.Text
Print #f, "FontName=item0 (" & Combo1.Text & ") err=" & Err.Number & " now=" & Label1.FontName
Err.Clear
Label1.FontName = "No Such Font Name"
Print #f, "FontName=nonexistent err=" & Err.Number & " now=" & Label1.FontName
Err.Clear
Label1.FontName = Mid(Combo1.List(5), 2)
Print #f, "FontName=item5 without @ err=" & Err.Number & " now=" & Label1.FontName
Dim bad As Integer
For i = 0 To Screen.FontCount - 1
    Err.Clear
    Label1.FontName = Screen.Fonts(i)
    If Err.Number <> 0 Then bad = bad + 1: Print #f, "rejected: " & Screen.Fonts(i)
Next
Print #f, "rejected total=" & bad
Close #f
End
```

vb6.exe wrote:

```text
FontCount=154 ListCount=154 at-fonts=26
default FontName=MS Sans Serif
ListIndex=5 err=0 Text=@Microsoft JhengHei UI Light
FontName=item5 err=0 now=@Microsoft JhengHei UI Light
FontName=item0 (@Malgun Gothic) err=0 now=@Malgun Gothic
FontName=nonexistent err=380 now=@Malgun Gothic
FontName=item5 without @ err=0 now=Microsoft JhengHei UI Light
rejected total=0
```

The first seven lines are from a run made before the final loop was added. The code above them didn't change.

So **`FontName` takes every name `Screen.Fonts` lists and reads it back as listed**, including:
- the 26 vertical `@` faces;
- charset aliases such as `Arial CE`;
- weights such as `Segoe UI Light`;
- symbol fonts.

A name no font has is 380, and `FontName` keeps its previous value, here `@Malgun Gothic`, not the form's default.

**Probe 2, the charset each sets, native and p-code.** A form with `Label1`, and this procedure, called from
`Form_Load` with each name below after a line reading back the default:

```vb
Private Sub Probe(ByVal f As Integer, ByVal n As String)
    Label1.FontName = "MS Sans Serif"
    Label1.Font.Charset = 0
    On Error Resume Next
    Label1.FontName = n
    Print #f, n & " | err=" & Err.Number & " | FontName=" & Label1.FontName & " | Charset=" & Label1.Font.Charset
    On Error GoTo 0
End Sub
```

The native and p-code builds wrote the same lines. Every row had `err=0` and read `FontName` back as assigned. The
default was `MS Sans Serif`, Charset 0.

| Name assigned, from Charset 0 | `Font.Charset` after |
|---|---|
| `Arial` | 0 |
| `Arial CE` | 238 |
| `Arial CYR` | 204 |
| `Arial Greek` | 161 |
| `@Malgun Gothic`, `@MS Gothic`, `@SimSun` | 0 |
| `Segoe UI Light` | 0 |
| `Symbol`, `Wingdings` | 2 |

**What this overturned.** HexIDE took a name only if its own renderer had a family of exactly that name, or it was
one of the Windows text fonts measured above. Run on the same guest, it refused 124 of the 154, among them
every `@` face, every charset alias and most weights.

The first fix for that gave every face but a symbol font charset 0. It had assumed the charset an alias stands
for was left alone, and Probe 2 overturned that: `Arial CE` is 238.

**The rule HexIDE applies, which fits every row but is not proven by them:** 0 where Windows also lists the face with
charset 0, as it does the `@` faces and `Segoe UI Light`; otherwise the charset Windows lists it with.

**Unmeasured:**
- a starting Charset other than 0, since each row resets to 0 first;
- a face Windows lists with several charsets and not 0;
- any Font but a Label's.

**In HexIDE (#6968):** on Windows, `FontName` also takes any face GDI lists, in GDI's spelling and with the charset
the rule above gives. It draws the face in the renderer's nearest match. Off Windows nothing changed, since `Screen.Fonts`
lists the renderer's own families there.
