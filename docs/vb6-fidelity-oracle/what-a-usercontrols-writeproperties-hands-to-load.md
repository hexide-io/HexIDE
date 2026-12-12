## What a UserControl's WriteProperties hands to `Load` (2026-12-12, #6848, `/make`, native and p-code, SP6)

**The question.** `Load` of a new element of a UserControl array runs the template's WriteProperties first. The new
element's ReadProperties then reads what it wrote, as
[More of the extender, and what `Load` reads from the template](a-usercontrols-extender-read-from-inside-it.md#more-of-the-extender-and-what-load-reads-from-the-template-runs-3-to-5-2026-12-12-6701-6800)
measured with a Long `Value`. #6848 asks what else that bag carries:
- which value types, and in which type each comes back;
- what a default argument does;
- odd names, a name written twice, and objects;
- reading the bag while it's being written, and reading a name that wasn't written.

**The rig.**
- **Build:** VB6 SP6 (VB6.EXE 6.00.9782), `/make`, native code and p-code, on a clone of the oracle VM. Each EXE ran in
  the guest's session 0, over PowerShell Direct.
- **The project:** a Standard EXE that references OLE Automation, with its own `UserControl1` and a `Form1`.
  - `Form1` holds the template `UC1(0)`, saved with only its place, size and extent.
  - `Form_Load` runs `Load UC1(1)` under `On Error Resume Next`, logs `Err.Number`, and ends.
- **`UserControl1`** logs to a file.
  - **Initialize** logs its own name only. It doesn't read `Extender`, which would change the order of the events
    after it.
  - **WriteProperties** logs its instance's `Extender.Index` and `Ambient.UserMode`, then returns at once when
    `UserMode` is False. Otherwise it makes the row's writes under `On Error Resume Next`, logging `Err.Number` after
    each.
  - **ReadProperties** reads each name back with `Set`, falling back to a plain assignment when the value isn't an
    object. It logs the error, or `TypeName`, `VarType` and the value.
- **Why WriteProperties returns at design time.** `/make` runs a design-time WriteProperties and builds what it writes
  into the EXE. With it returning there, the template's own ReadProperties at form load got 327 for every name, so every
  value below came from the bag `Load` filled. A second build that let the design-time write through is the
  **ungated** column of the table on `Dup` and `Nothing` below.
- **Three projects carried the rows:** values, objects, and names. Each was built both ways, and native code and p-code
  logged every row identically.

### Values

| The template's WriteProperties | Write's error | The new element's `ReadProperty(name)` |
|---|---|---|
| `"In"`, `5` | 0 | Integer 5 |
| `"Lg"`, `5&` | 0 | Long 5 |
| `"S"`, `"abc"` | 0 | String "abc" |
| `"Bo"`, `True` | 0 | Boolean True |
| `"Sg"`, `CSng(1.5)` | 0 | Single 1.5 |
| `"D"`, `0.1#` | 0 | Double 0.1 |
| `"C"`, `CCur(1.5)` | 0 | Currency 1.5 |
| `"Dt"`, `#1/2/2003 4:05:06 AM#` | 0 | Date, 2 January 2003 04:05:06 |
| `"By"`, `CByte(7)` | 0 | **Integer** 7 |
| `"E"`, `Empty` | 0 | **String**, empty |
| `"Nl"`, `Null` | 0 | Null |

**With a default argument equal to the value,** each of `"abc"`, `True`, `CSng(1.5)`, `0.1#`, `CCur(1.5)`, the Date
and `CByte(7)` wrote with error 0, and the read raised **327**, "Data value named '…' not found". The value wasn't kept.

**With a default different from the value,** each came back as in the table above: `"abc"` with `"x"`, `True` with
`False`, `CSng(1.5)` with `CSng(2)`, `0.1#` with `0.2#`, `CCur(1.5)` with `CCur(2)`, the Date with `#1/1/2000#`, and
`CByte(7)` with `CByte(8)`, which still came back an Integer.

### Objects and arrays

| Written | Write's error | Read |
|---|---|---|
| `"A"`, `Array(1, "two", 3.5)` | **328**, "Illegal parameter. Can't write arrays" | 327 |
| `"F"`, a `New StdFont` set to Arial, 12, bold | 0 | a Font: Arial, 12, bold |
| `"P"`, `LoadPicture` of a 2×2 bitmap | 0 | a Picture: `Type` 1, a non-zero `Handle`, `Width` 53 |
| `"N"`, `Nothing` | 0 | **327** |

`VarType` read 8 for the Font and 3 for the Picture. Those are the types of each object's default member, `Name` and
`Handle`, not something the bag stores.

### Names, a name written twice, and reading while writing

| Written | Write's error | Read |
|---|---|---|
| `""`, `1` | **5**, "Invalid procedure call or argument" | `ReadProperty("")`: **5** |
| `5`, `2`: an Integer where the name goes | 0 | `ReadProperty("5")`: Integer 2 |
| `True`, `3` | 0 | `ReadProperty("True")`: Integer 3 |
| `"Dup"`, `1`, then `"Dup"`, `2` | 0, 0 | Integer **2** |
| `"S"`, `"abc"`, then, still inside WriteProperties, `PropBag.ReadProperty("S")`, `("S", "d")` and `("U9", 9)` | **425**, "Invalid object use", for each read | String "abc" |
| not written | | `ReadProperty("U1")`: 327. `("U2", 7)`: Integer 7. `("U3", "x")`: String "x" |

**`Dup` and `Nothing`, crossed.** A first reading of these two rows (#6849, since closed) came from a rig whose
`/make` stored values. It gave `Dup` as Integer 1 and `Nothing` as Nothing, and its `Nothing` row read with a default
of `Nothing`. One project
was built gated and ungated, each native and p-code, and all four runs logged the same:

| Written | Read | Gated and ungated |
|---|---|---|
| `"Dup"`, `1`, then `"Dup"`, `2` | `ReadProperty("Dup")` | Integer 2 |
| | `ReadProperty("Dup", "dD")` | Integer 2 |
| `"Dup2"`, `1`, then `"Dup2"`, `"two"` | `ReadProperty("Dup2")` | String "two" |
| `"N"`, `Nothing`, error 0 | `ReadProperty("N")` | 327 |
| | `ReadProperty("N", Nothing)` | Nothing, the default |
| | `ReadProperty("N", "dN")` | String "dN", the default |

### What the rows show

- **Scalars come back in their own type, except two.**
  - A Byte comes back an **Integer**.
  - `Empty` comes back an empty **String**.
  - Null stays Null.
  These are the same as the rows for the build-time WriteProperties on
  [A UserControl's own PropertyBag](a-usercontrols-own-propertybag.md#what-the-build-time-writeproperties-stores-as-the-made-exe-reads-it),
  which goes through the EXE rather than straight to the next control.
- **A value equal to its default isn't kept,** so a read without a default raises 327.
- **The last write of a name wins,** and its type with it. The build-time row on the same page found the same.
- **`Nothing` isn't kept,** though writing it raises nothing. An array can't be written (328). A Font and a Picture are
  kept.
- **An empty name raises 5** on the write and on the read. A name given as a number or a Boolean is taken as its text.
- **The bag can't be read while it's being written:** 425, the error that writing to the bag inside ReadProperties
  raises on [A UserControl's own PropertyBag](a-usercontrols-own-propertybag.md).

**Also seen, and not a rule I'd defend.** In the objects project, whose last read in ReadProperties raised 327,
`Err.Number` read 327 in `Form_Load` straight after `Load UC1(1)`. In the two projects whose last read succeeded, it
read 0. So the error left by ReadProperties' last read was still in `Err` when `Load` returned. That's one observation
in two builds.

**Also seen, at build time:** `/make` ran Initialize and ReadProperties twice with `UserMode` False, then
WriteProperties once. The earlier page saw them once for a single instance. Here the one instance was an element of a
control array, and the rig doesn't say whether that's why.

**Not measured:**
- whether the Font read back is the object written or a copy (measured on 2026-12-12, in the next section: a copy);
- a Decimal, an Error value, and an object other than a Font or a Picture;
- a name differing only in case between the write and the read;
- the IDE's own run.

### The new element gets a copy of each object (2026-12-12, #6848, `/make`, native and p-code, SP6)

**The question.** Is an object read from `Load`'s bag the object the template wrote, or a copy? If it's the same object,
the template and the new element share it after `Load`, and a change through one shows through the other.

**The probe.** The rig above, gated, with a standard module holding the objects the template wrote:
- **The template's WriteProperties** writes three objects:
  - `"F"`, a `New StdFont` set to Arial, 12, bold;
  - `"P"`, `LoadPicture` of a 2×2 bitmap;
  - `"UF"`, its own `UserControl.Font`, after setting that to Arial, 12.
- **The new element's ReadProperties** reads each with `Set`. It compares each with `Is` and `ObjPtr`, then changes one
  side and reads the other.

Native code and p-code logged every row identically.

| Read | Compared with what was written | After a change |
|---|---|---|
| `"F"` | `Is`: False. `ObjPtr`: different. Name, Size and Bold the same | The read Font's `Bold = False` left the written one's True. The written one's `Italic = True` left the read one's False |
| `"P"` | `Is`: False. `ObjPtr`: different. `Handle`: different. `Type` 1 | |
| `"UF"` | `Is` the template's `UserControl.Font`: False. Name and Size the same | |
| `Set UserControl.Font = ` the `"UF"` read | The new element's `UserControl.Font Is` the read Font: **True**. `Is` the template's: False | The new element's `Font.Bold = True` left the template's False |

**What the rows show.**
- **The bag hands the new element a copy of each object,** with the same properties. A Picture is a new bitmap, with a
  handle of its own. The template and the new element share no Font or Picture after `Load`, and a change to one
  doesn't reach the other.
- **`Set UserControl.Font = f` keeps the reference it's given:** afterwards `UserControl.Font Is f`. This was measured
  only on the copy from the bag.

**The copy is taken at the write.** A second build changed each object after writing it, still inside the template's
WriteProperties: the StdFont `"F"` to Courier New with Bold False, and the template's `UserControl.Font`, written as
`"UF"`, to Bold True and Size 20. Native code and p-code logged the same:

| Read in the new element | As written | As changed after the write | Read |
|---|---|---|---|
| `"F"` | Arial, 12, Bold True | Courier New, Bold False | Arial, 12, Bold True |
| `"UF"` | Arial, 12, Bold False | Size 20, Bold True | Arial, 12, Bold False |

So what the new element reads is each object as it stood when it was written.
