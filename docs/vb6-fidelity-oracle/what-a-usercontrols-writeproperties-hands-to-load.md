## What a UserControl's WriteProperties hands to `Load` (2026-12-12, #6848, `/make`, native and p-code, SP6)

**The question.** `Load` of a UserControl array element runs the template's WriteProperties first, and the new
element's ReadProperties reads what it wrote. That's in
[a-usercontrols-extender-read-from-inside-it.md](a-usercontrols-extender-read-from-inside-it.md), where only a Long
`Value` was written. Which values does that bag carry, of what type, and what does it do with defaults, odd names and
repeated writes?

**The probe.**
- **Build:** VB6 SP6, `/make`, native code and p-code, a project referencing OLE Automation, run on the guest's console.
  Both builds logged every row identically.
- **The form:** one element of a `UcP` array, `UcP1(0)`, saved with no property lines but its place and extent.
  `Form_Load` sets the template's `S`, a Public String, to "abc", then runs `Load UcP1(1)`.
- **UcP's WriteProperties** makes the writes below, each under `On Error Resume Next`, logging `Err.Number`. It then
  calls `PropBag.ReadProperty("S", "zz")`.
- **UcP's ReadProperties** reads each name back with a String default, and logs the error, or the value's `TypeName`
  and value. It then reads a name never written, with no default, and reads `F` and `N` into an `Object` with `Set`.

| Written in the template's WriteProperties | Write's error | Read in the new element's ReadProperties |
|---|---|---|
| `"S"`, the template's `S` ("abc"), default `""` | 0 | String "abc" |
| `"S2"`, `"dflt"`, default `"dflt"` | 0 | **the read's default**, String "other" |
| `"S3"`, `"x"`, no default | 0 | String "x" |
| `"B"`, `True`, default `False` | 0 | Boolean True |
| `"B2"`, `False`, default `False` | 0 | **the read's default**, String "dB2" |
| `"Sg"`, `1.5!`, default `0` | 0 | Single 1.5 |
| `"D"`, `2.25#`, default `0` | 0 | Double 2.25 |
| `"Cy"`, `3.5@`, default `0` | 0 | Currency 3.5 |
| `"Dt"`, `#1/2/2003#`, default `0` | 0 | Date 2 January 2003 |
| `"By"`, `CByte(7)`, default `0` | 0 | **Integer** 7 |
| `"Arr"`, `Array(1, 2)` | **328** | the read's default, String "dArr" |
| `"F"`, a `New StdFont` set to Arial 12 | 0 | with `Set`, a Font: Arial, 12 |
| `"N"`, `Nothing` | 0 | with `Set`, Nothing |
| `""`, `5` | **5** | reading `""`: **5** |
| `5`, an Integer name, `6` | 0 | reading `"5"`: Integer 6 |
| `"Dup"`, `1`, then `"Dup"`, `2` | 0, 0 | Integer **1** |
| not written: `"NotWritten"` | | with a default, the default; with none, **327** |
| `PropBag.ReadProperty("S", "zz")` inside WriteProperties | **425** | |

**What the rows show.**
- **Scalars come back in their own type, except a Byte, which comes back an Integer** (discriminating:
  `"By"`, `CByte(7)`, default `0`; rules out every value keeping its type).
- **A value equal to the default it's written with isn't kept,** so the read gets its own default
  (discriminating: `"S2"`, `"dflt"`, default `"dflt"`, `"B2"`, `False`, default `False`; rules out the value being kept
  either way).
- **The first write of a name wins** (scope: the rows above).
- **An array can't be written (328), an empty name is 5 to write or read, and the bag can't be read while it's being
  written (425)** (scope: the rows above).

**Also seen, reasoned and not checked.** At form load, before any `Load`, the template's own ReadProperties read
`S3` "x", `B` True and the other written values, as the new element did. The `.frm` held none of them. So `/make`
appears to have run WriteProperties when it compiled the form, and built the values it wrote into the EXE. The template's
`S` read its default, "dS", since `S` was "" then and was left out as equal to its default.

**Not measured:** a `StdPicture` holding a picture; whether the Font read back is the object written or a copy; `Null`,
`Empty`, an Error value and a `Decimal`; an object other than a Font; a name differing only in case between write and
read.
