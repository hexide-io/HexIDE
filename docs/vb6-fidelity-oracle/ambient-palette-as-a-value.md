## `Ambient.Palette` used as a value, compared with itself, and its other members (2026-12-22, #7699, SP6)

**The question.** `Ambient.Palette` is a Picture whose handle is 0 (#7581, `a-usercontrols-own-properties-at-run-time.md`). What do `VarType` and
`IsNumeric` say of it, is it the same object twice, and which of its members answer?

**The probe.** VB6 SP6, `/make` as native code and as p-code, run unelevated on the Win10 guest's console by hexide-docs. The two builds logged the same lines. A row that didn't compile was a project of its own. The code runs inside a UserControl on a shown form. `v` is a Variant and `q` is `As Object`; the result is `v`'s `TypeName` and value.

| Statement | Result |
|---|---|
| `v = VarType(Ambient.Palette)` | Long 3 |
| `v = IsNumeric(Ambient.Palette)` | Boolean True |
| `v = IsObject(Ambient.Palette)` | Boolean True |
| `v = TypeName(Ambient.Palette)` | String Picture |
| `v = (Ambient.Palette Is Ambient.Palette)` | Boolean False |
| `Set q = Ambient.Palette: v = (q Is Ambient.Palette)` | Boolean False |
| `Set q = Ambient.Palette: v = VarType(q) & "," & IsNumeric(q)` | String 3,True |
| `Set q = Ambient.Palette: v = q` | Long 0 |
| `v = Ambient.Palette + 1` | Long 1 |
| `v = Ambient.Palette.hPal` | **-2147467259** Method '~' of object '~' failed |
| `v = Ambient.Palette.KeepOriginalFormat` | **438** Object doesn't support this property or method |
| `v = Ambient.Palette.Attributes` | **438** Object doesn't support this property or method |
| `v = Ambient.Palette.CurDC` | **438** Object doesn't support this property or method |
| `Set q = Ambient.Palette: q.KeepOriginalFormat = True: v = q.KeepOriginalFormat` | **438** Object doesn't support this property or method |
| `Set q = Ambient.Palette: q.Render UserControl.hDC, 0, 0, 1, 1, 0, 0, 1, 1, 0: v = "rendered"` | **13** Type mismatch |
| `Set UserControl.Picture = Ambient.Palette: v = UserControl.Picture.Type` | Integer 0 |
| `Set q = UserControl.Picture: v = VarType(q) & "," & IsNumeric(q)` | String 3,True |
| `Set q = LoadPicture(): v = VarType(q) & "," & IsNumeric(q)` | String 3,True |

**What it shows.**
- **It reads as its handle,** as any picture does: `VarType` is 3, `IsNumeric` is True, and `v = q` is Long 0. The two rows on other empty
  pictures, a UserControl's `Picture` and `LoadPicture()`, agree.
- **Each read gives a new object.** `Ambient.Palette Is Ambient.Palette` is False, and so is a kept one against a new one.
- **`KeepOriginalFormat`, `Attributes` and `CurDC` are 438,** and `hPal` fails with the automation error. An empty picture has no palette.

**Not measured:** `Render` with arguments of the right types (the row's 13 is about its arguments); a form whose palette is set.
