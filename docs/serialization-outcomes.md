# Serialization outcomes — the acceptance framework

Decided 2026-08-11. The axis for judging any round-trip defect: **what does it do to the user's file?**
This replaces ad-hoc severity labels, which kept conflating "ugly diff" with "destroyed project".

> **The framework stands; the numbers in it are the 2026-08-11 position.** Where this file says "0/22",
> read it as the state that prompted the decision, not the state today — that is now **22 of 22**, since
> #60 carried the last one's ImageList pictures through a save. The prediction below was borne out: pass-through landed, and it
> moved the number without the text writer changing. The live figure is `KnownVb6Failures` in
> `IDE/HexIDE.Runtime.Tests/SerializationCorpusTests.cs`.

## The five outcomes

| # | Outcome | Verdict |
|---|---|---|
| **0** | **Won't round-trip at all** — HexIDE refuses to open, or refuses to save | **Acceptable.** Honest and safe. |
| **1** | **Byte-identical round-trip** | Ideal. Required for text formats. |
| **2** | **Semantically-identical round-trip** — bytes differ, meaning does not | Acceptable for companion binaries. Interim only for text. |
| **3** | **Works in HexIDE, fails in VB6** | **Worst outcome in the set.** Never acceptable. |
| **4** | **Outright broken** — the file is corrupt or unloadable anywhere | Never acceptable. |

### Why 0 is its own category, not a flavour of 4

Refusing to open a file is *safe*: nothing is damaged, the original is intact, and the fix is entirely on
our side. Saving a file that then cannot be loaded is *destructive*. Both look like "it's broken" from the
outside; the blast radius is opposite. Any defect we cannot fix in time should be moved **into** category 0
deliberately — refuse the operation — rather than left to produce a 3 or a 4.

### Why 3 is worse than 4

Outright breakage announces itself immediately: you try to open the file and it fails, while you still have
the original and remember what you did. Category 3 is silent. You work in HexIDE for a week, committing as
you go, and discover the problem when you try to return to VB6 — by which point the last good version may
be gone from your working tree.

**Any finding in category 3 is a launch blocker regardless of how narrow it looks.** Issue #22 (menu
shortcuts) is the canonical example: the form still opens perfectly in HexIDE.

## Line endings on save

| Input | Save |
|---|---|
| A VB6 `.frm`, `.ctl`, `.pag` or `.vbp` read with LF-only line endings | The designer reader converts code line endings to CRLF at load, and the file opens without unsaved changes. A save writes CRLF throughout, including project extension sections and `.vbp` text-tab saves. Quoted values and companion records retain their contents. VB6 SP6 refused to load the LF-only form in [#6858](https://github.com/hexide-io/HexIDE/issues/6858). |

## Save refusals after editing

| Edit | Save |
|---|---|
| A VB6 designer property would be written quoted with a CR, LF or NUL | The IDE names each affected property and refuses the entire save or Make before writing any file. A value emitted to a companion record or omitted by the writer can still save. Dirty checks, header refresh and recovery renders also work when a quoted NUL sits beside a companion citation. [#6687](https://github.com/hexide-io/HexIDE/issues/6687), [#6771](https://github.com/hexide-io/HexIDE/issues/6771) |

## Unchanged project members

Save Project and Save All preserve the bytes and modification times of an unchanged member when its
source and any companion it would write still exist. The same rule applies when Save Project As keeps
the member at its existing path. The close prompt and the save use the same render baseline, so a
difference between the original file and HexIDE's rendering alone does not trigger a write. An
unchanged member left on disk is omitted from the refusal report. A member's own Save and Save As
still write it. A designer can still recreate a missing companion from the loaded model.

VB6 SP6's Save Project and the member's own saves are recorded in the
[member attribute oracle](vb6-fidelity-oracle/member-attributes-where-vb6-attaches-them-and-what-its-ide-writes.md),
[oracle PR #6712](https://github.com/hexide-io/HexIDE/pull/6712) and
[oracle PR #6836](https://github.com/hexide-io/HexIDE/pull/6836).
[#6711](https://github.com/hexide-io/HexIDE/issues/6711) extends the rule to HexIDE's Save Project As.
The group probe left both `.vbp` files alone in one run with hand-written projects. HexIDE's Save All
continues to save the project files with the `.vbg`.

## A pixel form made at another display scaling

A form with `ScaleMode = 3` holds its `ScaleWidth` and `ScaleHeight` in pixels of the display it was made on. **HexIDE keeps those
lines until the form is resized, and VB6 doesn't. That's on purpose** ([#8959](https://github.com/hexide-io/HexIDE/issues/8959)): a
changed caption changes one line of the file, and two people at different scalings don't change the others back and forth.

A form made at 150%, after its caption was changed and it was saved at 96 DPI. VB6's column is SP6, saved from its IDE:

| Line | In the file | VB6 writes | HexIDE writes |
|---|---|---|---|
| `ClientHeight` | 11950 | 11955 | 11950 |
| `ClientWidth` | 19090 | 19095 | 19090 |
| `ScaleHeight` | 1195 | 797 | 1195 |
| `ScaleWidth` | 1909 | 1273 | 1909 |

## Recovered load errors

| Input | Load and run | Save |
|---|---|---|
| A control at level 25 below a `VB.Form`, `VB.UserControl`, `VB.PropertyPage` or `VB.MDIForm` | Drops that control and its entire subtree before TabStrip validation or recursive loading. Logs `Line N: Maximum nesting level for controls exceeded with Name.` once per dropped control, in file order, at its first child's `Begin` or its own `End` after its properties. Level 24 loads without nesting errors. | All four roots require a new file, preserving the original bytes and modification time. The binary save gate counts citations from the controls that will be written. For an MDIForm, that includes dropped controls because the writer uses its original designer header (#5313). |
| An MDIForm designer header cites a missing companion record ([#7122](https://github.com/hexide-io/HexIDE/issues/7122)) | Reports the property and its control once. The render omits the citing line, including inside a `BeginProperty` block, and retains the remaining header lines and their line endings. | The save gate counts the missing record from the original source and holds the form read-only. |
| A control's negative Width or Height | Reads 0, with `Line N: Property Width/Height in Control could not be set.` at the control's Begin line; the designer remains editable and F5 runs | Save, Save Project and Save Project Group ask for a new form path. Cancellation writes nothing; noninteractive in-place writes refuse. After Save As, normal saves resume. The original bytes and modification time stay unchanged. |
| A repeated modelled property with at least one readable line and an unreadable line matching #4317's refusal shapes | Logs each refused line and keeps the last readable value. The form remains editable. | Requires Save As and leaves the source bytes and modification time unchanged. A rewritten designer header contains the readable value. A `VB.MDIForm` writes its original designer header, including refused lines (#5313). |
| A string or `Tag` value that is a whole `.frx` citation HexIDE can't decode ([#6731](https://github.com/hexide-io/HexIDE/issues/6731)) | Leaves the property unset. The designer's Properties window shows a read-only `(binary)` row in the property's usual place. `Tag` and `ToolTipText` refuse when read or shown, and an assignment clears the refusal. This includes plain and dollar-prefixed citations on a carried FlatScrollBar ([#6782](https://github.com/hexide-io/HexIDE/issues/6782)). Other properties refuse at form load. Each refusal names the control, property and cause. For invalid ANSI bytes, the cause names the code page ([#6771](https://github.com/hexide-io/HexIDE/issues/6771)). A Dropdown List ignores its saved `Text` at run time. | Save carries a dollar-prefixed `Caption` or `Tag` with its record where the form is otherwise saveable. The binary save gate still refuses Save and Save As for uncaptured records and properties marked unsaveable. |
| A TextBox `Text` companion record over 65,535 bytes ([#6724](https://github.com/hexide-io/HexIDE/issues/6724)) | Leaves `Text` unset, as for any citation HexIDE can't decode ([#6731](https://github.com/hexide-io/HexIDE/issues/6731)). The run refuses at form load and reports the size limit. | The faithful-save guard refuses Save and Save As, leaving the original files unchanged. VB6 rejects raw line breaks inside quoted values ([oracle PR #6686](https://github.com/hexide-io/HexIDE/pull/6686)). |
| A TabStrip tab's `Caption`, `Key`, `Tag`, `ToolTipText` or `ImageKey`, a MaskEdBox's `Format`, `Mask` or `PromptChar`, or an ImageList image's `Key` or `Tag` in the companion ([#6731](https://github.com/hexide-io/HexIDE/issues/6731)) | Loads the citation as the text, and a run shows it so. | The form is read-only, and the reason names the control and the property. Save, Save As, Make, a VB6 build of unsaved work and the backup refuse it, and its files stay as they are. HexIDE writes these controls' lines anew, and the text would be lost. |
| A TextBox `Text` companion record whose decoded text would save quoted with a NUL ([#6750](https://github.com/hexide-io/HexIDE/issues/6750)) | Leaves `Text` unset. The run refuses at form load under the same unreadable-citation rule. | The faithful-save guard refuses Save and Save As, leaving the original files unchanged. |
| A form, UserControl or PropertyPage that HexIDE reads and then can't write, because a control's writer isn't finished or is at fault ([#9238](https://github.com/hexide-io/HexIDE/issues/9238)) | The project opens as any other. That document is read-only and doesn't count as changed, and the log has the reason. The Properties window can still change it, and from the first change on it counts as changed, so closing asks. | Save and Save As refuse it and say why. A save of the project leaves it on disk as it is, and writes the others. |

Whole dollar-prefixed citations load as text for captions on forms, Labels, CommandButtons, Frames, CheckBoxes,
OptionButtons and menus, modelled tooltips, modelled tags outside menus, and editable ComboBox text. These records and
TextBox text records read and write text outside ASCII in the form's ANSI code page. The threshold of 131,
the limit of 65,535 and the record lengths all count bytes. UTF-8 and byte-for-byte fallback forms keep
ASCII-only records, as do reads without a known code page. A save refuses a character the form's code page cannot
represent. Saves cite supported values holding CR or LF or at least 131 bytes, and quote short values. This
includes menu captions with ASCII line breaks. Mixed non-ASCII text and line breaks retain the existing
refusal, as do otherwise unreadable NUL cases. Unreadable dollar-prefixed `Caption` and
`Tag` values log an invalid value and carry the original line and record. Unreadable tooltips, ComboBox text
and plain citations on these properties leave the property unset and use the existing binary save gate.
VB6's saves ground the encoding for the measured owners and values. HexIDE applies the same encoding to
the other supported owners, line-break combinations and in-range ASCII control characters.
[#6687](https://github.com/hexide-io/HexIDE/issues/6687), [oracle PR #6699](https://github.com/hexide-io/HexIDE/pull/6699),
[oracle PR #6747](https://github.com/hexide-io/HexIDE/pull/6747), [oracle PR #6794](https://github.com/hexide-io/HexIDE/pull/6794)

The Dropdown List exception follows the measured handling of saved `Text`.
[ComboBox text oracle](vb6-fidelity-oracle/a-comboboxs-text-at-each-style-from-code.md)

Measured in VB6 SP6's IDE: [oracle PR #4350](https://github.com/hexide-io/HexIDE/pull/4350),
recorded in [#4179's revised decision](https://github.com/hexide-io/HexIDE/issues/4179).
Zero and small sizes and negative positions retain their existing behaviour; size floors are separate.
This recovery uses `FormDefinition.LoadedWithErrors`, independently of the read-only faithful-save gate.
A `ScaleMode` VB6 refuses, on a form or a PictureBox, recovers the same way: a number it has no scale for is kept, and one it
can't read is left out of the new file ([#7791](https://github.com/hexide-io/HexIDE/issues/7791)).
The same flag protects a UserControl or PropertyPage for any recovered load error. Save and Save As
ask for a new path, warn if the original is chosen, and clear the flag after writing a new file.
Noninteractive in-place writes refuse. Make still packages a temporary copy of each and retains
the original's protection. Restoring a backup into the open designer module also retains that
protection. [#6100](https://github.com/hexide-io/HexIDE/issues/6100)

For a designer file that loaded with errors, the guard also treats a file link, directory link or
junction to the original as the original. Windows short names are expanded only after the path is
checked to stay local or on the original file's share. [#6109](https://github.com/hexide-io/HexIDE/issues/6109)

The nesting boundary, diagnostic line and subtree drop for forms follow the
[VB6 SP6 measurements](vb6-fidelity-oracle/how-deep-controls-nest-in-a-form.md)
([#6004](https://github.com/hexide-io/HexIDE/issues/6004), completing #5948). Each root counts as depth 1,
so the drop at level 25 bounds the walk before it can reach #5937's former depth-100 crash guard.
VB6 SP6 applies the same limit to UserControl, PropertyPage and MDIForm. The follow-up probes also confirm
carried-control drops, multiple drops in file order, companion records on Save As, tab order, preserved
event code and the order of load errors. The supervisor ruled that all four roots check TabStrips after
dropping controls, pending a VB6 TabStrip measurement. [#6016](https://github.com/hexide-io/HexIDE/issues/6016),
[oracle PR #6082](https://github.com/hexide-io/HexIDE/pull/6082).

Duplicate recovery follows [#4096's IDE measurement](https://github.com/hexide-io/HexIDE/issues/4096#issuecomment-6915523429)
and [#4317's scoped decision](https://github.com/hexide-io/HexIDE/issues/4317). When a repeated property
has a readable line, the loader skips each qualifying refused line in either order. On a twips `VB.Form`
without outer geometry, two qualifying unreadable `ClientHeight` lines load the default client rectangle.
Two such CommandButton `Height` lines load 480 twips. For each recovery the reader logs both invalid
values, drops the raw lines and requires Save As. The remaining no-readable-line duplicates keep the
read-only hold under #4317.
[#6147](https://github.com/hexide-io/HexIDE/issues/6147), [#6152](https://github.com/hexide-io/HexIDE/issues/6152),
[Oracle PR #6135](https://github.com/hexide-io/HexIDE/pull/6135),
[Save As measurements in oracle PR #6145](https://github.com/hexide-io/HexIDE/pull/6145).

Quoted values and unrecognised letter-leading text qualify on properties other than String and Boolean.
Single and Double properties also recover ampersand-leading text. The refused words `True`, `False`,
`NaN` and `Infinity` qualify without regard to case on properties other than String and Boolean.
Extending the measured words to other unrecognised words and applying recovery across properties are
reasoned generalisations. String and Boolean properties retain their existing handling. Other unreadable
duplicates retain the read-only hold, including values VB6 accepts that HexIDE cannot read.
[Refused-text measurements in oracle PR #4987](https://github.com/hexide-io/HexIDE/pull/4987),
[oracle PR #6135](https://github.com/hexide-io/HexIDE/pull/6135).

HexIDE continues to save an explicitly supplied client height of 2000 twips where VB6 snapped it to 1995.
When either client dimension is missing on a sizable `VB.Form` (`BorderStyle` 2 or 5) with a title bar and no
menu, the form loads and saves the whole default client rectangle, including on an MDI child. VB6 gave its other
frames, a menu and a form with no title bar other values ([oracle PR #6247](https://github.com/hexide-io/HexIDE/pull/6247)),
and those keep their existing handling, as does a checkbox ListBox (#6229). Intrinsic controls with measured defaults on such a form fill in
their measured missing sizes even when the form's own size is present. These sizes are twips inside
scaled containers too. Outer geometry outside the shape below, unmeasured roots and scales,
unmeasured control sizes and omitted position lines retain their existing handling.
[VB6 IDE measurements in oracle PRs #6226](https://github.com/hexide-io/HexIDE/pull/6226),
[#6236](https://github.com/hexide-io/HexIDE/pull/6236) and [#6244](https://github.com/hexide-io/HexIDE/pull/6244), [remaining cases #6229](https://github.com/hexide-io/HexIDE/issues/6229).

The measured direct children of a twips `VB.UserControl` without outer geometry load and save omitted dimensions
when the parent and child use regular MS Sans Serif 8.25. A ListBox with a saved width, and no `Height`, `Style`,
`IntegralHeight`, `Columns`, `Appearance` or `MultiSelect` line, takes 450 twips for its height. With both size lines omitted, a TextBox, CommandButton or Label takes
1200 × 480 twips, and a Dropdown List takes 1200 × 315. A project UserControl directly on a twips `VB.Form` without outer
geometry takes 3000 × 1125 twips when both size lines are omitted and its `.ctl` does not enable `InvisibleAtRuntime`.
Its saved `_ExtentX` and `_ExtentY` lines are preserved. The size defaults come from VB6 SP6 native and p-code runtime reads at 96 DPI.
[#6229](https://github.com/hexide-io/HexIDE/issues/6229), [oracle PR #7663](https://github.com/hexide-io/HexIDE/pull/7663).

| Input | Load and run | Save |
|---|---|---|
| A twips `VB.Form` with one readable, whole-twip line for each of `Left`, `Top`, `Width` and `Height`, in one of the measured frames below. The position is nonnegative and the size is 1800–28800 by 1200–18000 twips. Any client position lines must be readable. | Rounds the four outer edges to pixels at the measured 96 DPI (15 twips per pixel) and applies the measured frame to derive the client rectangle. The reader ignores any input `ClientLeft` and `ClientTop`. | The form's Save, Save As or a save after an edit writes the four `Client` lines and matching `ScaleWidth` and `ScaleHeight`, without outer lines (outcome 2). The corpus reports this as an expected normalisation. A project or group save leaves a clean form's `.frm` and `.frx` bytes and modification times intact. |

The measured frames exclude menus and true `MDIChild` lines. A sizable form can have an empty caption
and can omit its control box. Frames 0, 1, 3, 4 and 5 require a caption and a control box.
The [frame table](../openspec/specs/serialization-round-trip/spec.md#a-measured-outer-window-rectangle-supplies-the-missing-client-rectangle)
gives the insets and deductions. Both client size lines must be absent, with one exception. A captioned
sizable frame accepts and ignores a lone readable `ClientWidth` line.

For a `VB.Form` outside this gate, an axis with a readable outer line and no matching `Client` line
keeps that outer line on save, along with any readable `ScaleWidth` or `ScaleHeight` on the held axis.
The model keeps its existing client value and the reader derives no frame. Axes with a `Client` line
still use the offset-based outer geometry. Project and group saves leave these forms on disk when unchanged. If a held
axis's client value changes, the save refuses the whole operation before writing any files (outcome 0).
Undo restores the original lines and makes the form saveable again.
If a width or height line is held, the interpreter refuses to load the form for a run, naming the form,
the unmeasured input and #6736. A held position alone does not block an ordinary form from running.
An MDI child with a saved `StartUpPosition`, `Left` or `Top` line refuses at run time under #5313.
A child in the supported shape takes its initial geometry from the MDI workspace cascade.
[SP6 child measurements](https://github.com/hexide-io/HexIDE/pull/7076).
The VB6 SP6 Save Project probe edited a module and left both untouched forms alone. The save skip
extends to the additional frames using that result. The additional measurements are of saved rectangles.
[Oracle PR #6648](https://github.com/hexide-io/HexIDE/pull/6648),
[#6698](https://github.com/hexide-io/HexIDE/pull/6698), [#6712](https://github.com/hexide-io/HexIDE/pull/6712),
[#6748](https://github.com/hexide-io/HexIDE/pull/6748),
[#6711](https://github.com/hexide-io/HexIDE/issues/6711), [#6736](https://github.com/hexide-io/HexIDE/issues/6736).

In MS Sans Serif 8.25 at normal weight without italics, a Dropdown List loads and saves an omitted `Height` as 315 twips.
DriveListBox, DirListBox and FileListBox load and save 1200 by 480 twips in that font when both dimensions
are omitted. The plain, integral-height ListBox now also fills an omitted `Height` in Small Fonts 6.75,
5.25 and 3.75, and Times New Roman 18. [Oracle PR #6628](https://github.com/hexide-io/HexIDE/pull/6628),
[correction #6644](https://github.com/hexide-io/HexIDE/pull/6644).

## Designer files declared as code modules

A code module whose first non-blank line is `VERSION n.nn` (without `CLASS`), followed by
zero or more `Object = ` references and then `Begin `, carries
`UnfaithfulSaveCause.DesignerFileAsModule`. Both contributed projects and `.vbp` module entries retain
the whole file as code, with no split header, and hold it read-only. Saves, including Save As, refuse
before writing; editor input, server workspace edits, project-wide replacement and automation writes
refuse too. The reason names the file and the project or add-in that declared it a code module.

This moves the measured form and UserControl damage from outcome 4 to outcome 0
([#4459, measurements and decision](https://github.com/hexide-io/HexIDE/issues/4459)). A contributed
member keeps the kind its add-in declared; declaring the correct designer kind belongs to that add-in.
Ordinary `.bas` and `VERSION 1.0 CLASS` files retain their header split and writable save path.

## Target per format

| Format | Target | Why |
|---|---|---|
| `.vbg` | **1**, or **0** for mixed project kinds | Only `.vbp` members are safe: VB6 opens other extensions as code modules ([oracle PR #4308](https://github.com/hexide-io/HexIDE/pull/4308)). Mixed-group saves refuse before writing anything, pending #1206’s workspace descriptor |
| `.vbp` | **1** | Small key=value file; humans read its diffs |
| `.frm` / `.ctl` designer block | **1** | See "diffs are the real requirement" below. 2 is an interim state, not a resting place |
| `.cls` / `.bas` headers | **1** | These carry Instancing semantics; preserving what was read is both easier and safer than regenerating |
| `.frx` / `.ctx` / `.pgx` | **2** | Byte-identity is *not* required — see below |

### Companion binaries: 2 is the bar, and 1 arrives anyway

A control persisting through the COM interfaces (`IPersistStream`, `IPersistPropertyBag`) has no obligation
to emit identical bytes twice, and in practice does not. VB6 developers under source control already treat
`.frx` churn as noise. So byte-identity is not a fidelity requirement here and **must not be asserted**.

But for an *opaque* blob, byte-preservation is the only practical route to semantic identity — HexIDE cannot
ask an OCX whether the bytes it wrote are good. So pass-through lands at outcome 1 in practice. That is a
*means*, not a goal: we keep the bytes because it is the only way to guarantee meaning, not because the
bytes must match.

#### "Must not be asserted" is about the control, not about us

Read the paragraph above and then `SerializationCorpusTests.Forms_and_controls_round_trip_byte_for_byte`,
which fails a form as `BLOB-DIFF` when the companion it produces differs from the one it read, and the two
look like a direct contradiction. They are not, and the reason is worth stating because it is the whole
justification for the pass-through design.

They are obligations of **different parties**.

**The control that wrote the blob owes nothing.** Asked to persist twice, it may serialise an internal
buffer, re-render a bitmap, or walk an unordered collection, and emit different bytes each time with nothing
meaningful changed. That is why byte-identity must not be asserted *of a control's output*: a diff there is
not evidence of damage, and a test that treated it as such would fail on correct behaviour.

**The thing holding the blob owes everything**, and that is us. Three obligations, and they are the whole of
what HexIDE promises for content it cannot read:

1. **Give back exactly what you were given.** The bytes that came out of the file go back into the file.
2. **Do not reorder or reinterpret them.** A record's position is part of its identity, because that is what
   the designer file's citations address.
3. **Never emit a stream you were not handed.** If content did not arrive, no citation to it may leave.

So byte-identity *is* the right assertion — against our own output, never against a control's. The corpus
test is measuring whether we returned what we were lent, which is a question about us and has a definite
answer, not whether a control is deterministic, which is a question about someone else and does not.

Stated plainly like that because it needs no COM to be true or to be tested. The **rationale** is COM: this
is the data-handling half of what a container owes a control under `IPersistStream` /
`IPersistPropertyBag`. HexIDE is **not** a COM container — it calls no interface, instantiates no control,
and there is no COM code behind any of this. It owes the obligation because it is holding someone else's
data, and it discharges it by keeping the bytes still.

Each obligation is already enforced: (1) and (2) by the `BLOB-DIFF` arm of the corpus round-trip, (3) by the
citation-partition invariant from #148 and by `A_companion_nothing_cites_is_left_alone_rather_than_deleted`.
If one of those tests ever looks arbitrary, this is what it is testing.

### The two targets are coupled — text byte-identity depends on the blob strategy

The offsets live **in the text**:

```
Picture         =   "Form1.frx":0442
```

So renumbering blobs rewrites the `.frm` as well. **Byte-identical text is unachievable if the companion is
regenerated**, no matter how good the text writer is — every citation churns.

Pass-through resolves it: preserve the companion bytes at their original offsets and the citations are
unchanged too. That makes pass-through a **precondition for the text target**, not merely the safe choice
for blobs. The two decisions are one decision.

The exception is legitimate: if the user actually edits a blob-backed property, the citation *should*
change, and that diff is meaningful. What we are eliminating is churn with **no semantic change** — the
`.frx` renumbering itself and dragging thirty citation lines with it.

**Consequence for the current harness numbers:** part of today's 0/22 text failures are offset churn, not
text-writer defects — `FormSerializer` calls `FrxSerializer.Write`, which assigns fresh offsets, and those
propagate into every citation line. The text writer is bad, but the measurement currently overstates by an
unknown amount. Landing pass-through will move that number without touching the text writer at all, and
only then is the residual an honest measure of the writer.

### Text: diffs are the real requirement

Byte-identity for text formats is not polish, and the argument is not fidelity. If a save reorders thirty
properties, every commit becomes unreviewable, code review is impossible, and `git blame` is destroyed —
even though the file is perfectly valid. That is a usability failure in exactly the source-controlled
workflow this tool exists to serve.

Tolerating churn in binaries is forced; nobody extends it to text.

## Comprehension is a feature enabler, not only a fidelity cost

Preservation (keep the bytes) and comprehension (know what they mean) are separate problems, and only
preservation is needed for the outcomes above. But comprehension is not therefore worthless-until-someone-
edits-an-image — it unlocks product surface that does not exist today:

- **A resource editor.** VB6 shipped one as an add-in; a modern equivalent is a straightforward
  Evolution-tier win once the records can be decoded.
- **Resource nodes in the Project Explorer** — the images and data a form or UserControl actually carries,
  shown as children of it rather than hidden inside an opaque sibling file. That is a VS-shaped affordance
  on a VB6-shaped model: recognisable, and better.

**Two formats, not one.** They are often spoken of together and are genuinely different:

| File | Format | Scope |
|---|---|---|
| `.frx` / `.ctx` / `.pgx` | VB's own length-prefixed blob container (`06 03 00 00 6C 74 00 00 …`) | Per form / UserControl / PropertyPage |
| `.res` | Standard **Win32 RES** (`00 00 00 00 20 00 00 00 FF FF …`) | Project-level; what `LoadResString` / `LoadResPicture` read |

A resource editor would want both. The `.res` side is a documented Win32 format with no VB-specific
mystery; the `.frx` side is the one needing the record layouts.

So the sequencing stands — preservation first, because it is what stops damage — but comprehension should be
scheduled as **feature work with a fidelity dividend**, not as fidelity debt nobody wants to fund.

## How each outcome is detected

| Outcome | Detection | Where |
|---|---|---|
| 1 | Byte comparison after load+save | `SerializationCorpusTests.Forms_and_controls_round_trip_byte_for_byte` |
| 2 | Every offset the form cites resolves to a record, and that record is unchanged | `SerializationCorpusTests.Every_companion_offset_cited_by_a_form_resolves_to_a_blob` |
| 4 | Load failure on our own output | Implicit — a failed re-read |
| 0 | Deliberate refusal | `FormDefinition.CanSaveFaithfully` and `ModuleDefinition.CanSaveFaithfully`, consulted before a save |
| **3** | **Only the oracle can see this** | `Vb6OracleRoundTripTests` — round-trip through HexIDE, then `vb6.exe /make` |

**Category 3 is the only outcome we cannot detect by reasoning about our own code.** Every other check is
HexIDE marking its own homework. That is why the oracle lane exists and why it is worth its runtime: it is
the only gate that can fail for a reason we did not anticipate.

## Running the oracle lane

Slow (one `vb6.exe` process per corpus form) and Windows-only, so it is opt-in:

```sh
HEXIDE_ORACLE=1 dotnet test --project HexIDE.Runtime.Tests/HexIDE.Runtime.Tests.csproj -- --filter-method "*HexIDE_output_still_builds_in_vb6"
```

The oracle reports a visible skip when `HEXIDE_ORACLE` is not `1`, the VB6 compiler is absent, or no
Template forms are available. Empty serialization-corpus selections also skip visibly (#693). Tests
against the shipped corpus continue to run without a VB6 installation.

It is self-calibrating: each form is compiled **before** the round-trip as a control. A form VB6 cannot
build in the first place — a missing OCX, an unregistered dependency — is skipped rather than blamed on
HexIDE. Only "VB6 built the original but not our output" counts as a failure, which is category 3 exactly.

---

## Status: the gate is in place (2026-08-11)

> **Since then:** the parenting model landed (#84), so a container's children and a menu's items round-trip, and the gate
> now refuses only what still cannot be reproduced. The editing surface is gated as well: a form that cannot be saved
> faithfully is held read-only in the designer and the code window. The rest of this section is the 2026-08-11 position.

Forms HexIDE cannot reproduce are now **refused on save** rather than written. Detection is the deepest
`Begin` nesting seen at load: depth 1 is the root, 2 is the root plus direct children, and 3+ means a
container holding controls or a menu holding items — exactly the structure `FormDefinition.Components`
cannot represent, because it is flat and `ComponentInstance` has no parent link.

**This catches 12 of the 22 VB6-authored corpus forms**, which is a lot, and it is the honest number: those
are precisely the forms a save would flatten. The developer is told once per save which forms were skipped
and why; silence would be the worst outcome, protecting the file while letting them believe the edit landed.

The effect on the gates:

| | Before | After |
|---|--:|--:|
| Category-3 regressions (`Vb6OracleRoundTripTests`) | 5 | **0** |

That is a real resolution rather than a suppression. The failure this lane exists to catch is a file the
developer cannot reopen in VB6, and there is now no way to produce one — the defect moved from outcome 3
to outcome 0, which is the move this document recommends.

**What is still owed.** The refusal is enforced at the save path only; the designer and code editor will
still let a developer edit a form whose changes cannot be persisted, and they find out at save time. Gating
the *editing* surface is the follow-up, and it is the difference between "HexIDE protected my file" and
"HexIDE wasted my afternoon". When the parenting model lands and the refusal is lifted, the category-3
baseline must stay at zero on its own merits.
