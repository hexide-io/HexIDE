## The `App` object — and the difference between F5 and a compiled exe (2026-09-01, #136)

One probe project, three deliberately different `.vbp` keys — `Name="NameKey"`, `Title="TitleKey"`,
`ExeName32="ExeNameKey.exe"`, saved as `DesignTime.vbp` — so every answer names its own source instead of
identical strings agreeing by coincidence. Run twice: compiled with `/make`, and under **F5 in the IDE**.

| | compiled `.exe` | design time (F5) |
|---|---|---|
| `App.Title` | `TitleKey"` — the `Title=` key | `TitleKey"` — same |
| `App.EXEName` | `ExeNameKey` — the exe's filename, no extension | **`DesignTime` — the `.vbp` filename** |
| `App.Path` | the exe's folder | the project's folder |
| `App.ProductName` | follows `Title` | **empty** |
| `App.PrevInstance` | `False` | `False` |
| `App.Major` / `Minor` / `Revision` | `1` / `0` / `0` | same |
| `CompanyName`, `FileDescription`, `LegalCopyright`, `Comments` | empty when the version keys are unset | same |

**`App.EXEName` at design time is the `.vbp` filename** — not `ExeName32`, and not the project `Name`.
Both of those were present and different, and neither is what came back. This is the row worth having
measured: guessing "the project name" is the obvious answer and it is wrong.

**`App.ProductName` is empty at design time** but follows `Title` once compiled — it is read from the
version resource, which only a built exe has.

**With no `Title=` key at all**, a compiled `App.Title` falls back to the project `Name=` (measured
separately: `Name="verify"`, no `Title=` → `App.Title` = `verify`).

### Re-measured: the fallback is the `.vbp` file's name, and no quote is kept (2026-10-27, #1483)

Six projects, each `probe.vbp`, compiled as p-code on the guest's vb6.exe SP6. Each logged `App.Title`, `App.EXEName`
and `App.ProductName`:

| `.vbp` keys | `App.Title` | `EXEName` | `ProductName` |
|---|---|---|---|
| `ExeName32="beta.exe"`, `Name="Alpha"`, no `Title=` | **`probe`** | `beta` | `probe` |
| `Title="TitleKey"`, `ExeName32="ExeNameKey.exe"`, `Name="NameKey"` | **`TitleKey`** | `ExeNameKey` | `TitleKey` |
| the same three keys, `Title=` after the other two | `TitleKey` | `ExeNameKey` | `TitleKey` |
| `Title="Titled App"` | `Titled App` | `probe` | `Titled App` |
| `Title=Unquoted` | `Unquoted` | `probe` | `Unquoted` |
| `Title="LastKey"`, the file's last line | `LastKey` | `probe` | `LastKey` |

- **With no `Title=`, a compiled `App.Title` is the `.vbp` file's name.** It is not the project's `Name=` and not the
  exe's. The 2026-09-01 "verify" row fits this reading as well as the `Name=` one, and could not tell them apart.
- **No form of `Title=` kept its closing quote** on this guest, quoted or not, with a space or without, last line or
  not. The section below, measured on 2026-09-01, could not be reproduced. The cause is unknown. It may be the VB6
  build the oracle ran then (see "Which VB6 the oracle is"), or how that probe's file was written. The section is
  kept as it was measured.
- **Under F5 as well** (measured the same day). Each project was run in the VB6 IDE with `vb6.exe /run`, in the guest's
  console session:

  | `.vbp` | `App.Title` | `App.EXEName` | `App.ProductName` |
  |---|---|---|---|
  | `probe.vbp`: `Name="Alpha"`, `ExeName32="beta.exe"`, no `Title=` | `probe` | `probe` | empty |
  | `Gamma.vbp`: the same keys | **`Gamma`** | `Gamma` | empty |
  | `probe.vbp` with `Title="TitleKey"` | `TitleKey`, with no quote | `probe` | empty |

  So the fallback is the `.vbp` file's name both ways, and under F5 too no quote was kept.

### A VB6 defect: `Title=` keeps its closing quote

`Title="TitleValue"` yields `App.Title` = **`TitleValue"`**. `Title=UnquotedTitle` reads back clean, so it
is the quotes: VB6's `.vbp` reader strips the leading `"` and not the trailing one. It shows up under F5
as well as compiled, so it is the project-file reader rather than the resource writer.

This is not academic — **VB6's own templates write the key quoted**: `Title="Project1"` appears verbatim in
the `VB98\Template` corpus. So real VB6 projects carry a stray `"` at the end of `App.Title`.

**HexIDE strips both quotes.** Per the Fidelity Principle in `CLAUDE.md` — reproduce VB6's intended
behaviour, not its bugs — a trailing quote in an application's title is a defect, not a design. Recorded
here so the divergence is deliberate and traceable rather than a later "bug".

### Note on method

`scripts/vb6-oracle.ps1` covers the compiled column; the design-time column cannot be automated from here.
A `MsgBox` is modal, so a probe that opens one never writes its file unless something answers it, and reading a
caption from outside does not work either — a PowerShell Direct session cannot see the guest's interactive desktop and
enumerates zero windows session-wide. The F5 column was produced by pushing the project into the VM with
`Copy-Item -ToSession`, having a human press F5, and reading the output file back over the same session.
That is the pattern for any future design-time question.

**A compiled probe can answer its own `MsgBox` (2026-10-12).** A form `Timer` keeps firing while a `MsgBox` is
open in a compiled program. So the probe's own timer can find the box with `FindWindow`, read which buttons it
holds with `GetDlgItem`, and close or answer it with `PostMessage`. That needs no person and no view of the
desktop. It is how "RGB, QBColor and MsgBox's style" was measured, and its probe is the template. Only the F5
column still needs a person.

### `App.PrevInstance` in a compiled program (2026-12-25, #8695)

A `Sub Main` that writes `App.PrevInstance` to a file, waits, and writes it again. SP6, native code, on Windows 10. One copy was
started, and a second while the first ran:

| The second | Its `PrevInstance` |
|---|---|
| The same file | **True** |
| A copy in another folder, same name | False |
| A copy under another name, same folder | False |
| Another program with the same `Title=` | False |
| Another program whose file has the same name | False |
| The same file, after the first was ended by force | False |
| The same file, when the first is running in another Windows session of the same user, either way round | False |
| The same file as a plain user, when the first runs as administrator, and the other way round | **True** |

- **It's the file's full path, within one Windows session.** The title and the program's name alone make no difference.
- **It's settled at the start.** The second still says True after the first has ended, and the first never changes to True.
- **Any earlier copy counts, not only the first.** A third, started when the first had ended and the second still ran, says True.

**Not measured:** p-code, another user, the same file by another path (a short name, a network share, `subst`), and two that start at
the same moment.

### App's other members in a made program (2026-12-25, #8842, `/make`, native and p-code, SP6)

**The question.** `App` has 30 properties. Which type and value do the twelve have that nothing here covers yet?

**The probe.** VB6 SP6 `/make`, a Standard EXE with a `Sub Main`, one property a program, run on the Win10 guest on 2026-12-25 (hexide-vb6). Native code and p-code agree.

| `App.` | Type | Value |
|---|---|---|
| `hInstance` | Long | not 0 |
| `ThreadID` | Long | not 0 |
| `UnattendedApp` | Boolean | False |
| `RetainedProject` | Boolean | False |
| `NonModalAllowed` | Boolean | True |
| `OLEServerBusyTimeout`, `OLERequestPendingTimeout` | Long | 10000, 5000 |
| `OLEServerBusyRaiseError` | Boolean | False |
| `OLEServerBusyMsgText`, `OLERequestPendingMsgText` | String | "" |
| `OLEServerBusyMsgTitle`, `OLERequestPendingMsgTitle` | String | the program's title |

- **All 30 can be read** in a Standard EXE with no COM server in it, the OLE ones included.

**Not measured:** the same under F5; assigning to the OLE ones; their values in an ActiveX EXE.
