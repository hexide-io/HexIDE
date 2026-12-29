## Which expressions `Select Case` takes as typed, and which as Variants (2026-12-25, #8838, `/make`, native and p-code, SP6)

**The question.** `Select Case` compares a typed value and a Variant by different rules (`a-typed-selector-and-a-variant-one.md`). So what is `f And 4`, `v Like "a*"` or `Split(s)(0)`: typed, or a Variant?

**The probe.** VB6 SP6 `/make`, each EXE run on the Win10 guest on 2026-12-25 (hexide-vb6). For each of 350 expressions `E`, three selectors met the same 48 tests: `E` itself, a variable of `E`'s own type holding its value, and a Variant holding it. The tests were 12 values, each as `Case x`, `Case Is < x`, `Case Is > x`
and `Case x To x`. **Every expression went exactly as the typed variable did, or exactly as the Variant did.** 208 were typed and 136 Variants. For six Strings the 48 tests couldn't tell the two apart.

**Operators:**

| | |
|---|---|
| `And`, `Or`, `Xor`, `Eqv`, `Imp`, `Not`; `=`, `<`, `<>`; `+`, `-`, `*`, `/`, `\`, `Mod`, `^`, and a leading `-` | typed when every operand is typed, a Variant as soon as one operand is |
| `Like` | the same: `s Like "a*"` is typed, `v Like "a*"` a Variant |
| `&` | `t & t` is typed, and `Null & 9` a Variant: the literal Null counts as one |
| `h Is Nothing`, `TypeOf h Is Nd` | typed |

(discriminating: `v Like "a*"` beside `s Like "a*"`, both True; rules out going by the result's type)

**Functions.** Most were measured before, in "Which intrinsics are typed" and "The rest of the intrinsics" on that page, and every one I ran again gave the same answer (86 of them). New here:

| | |
|---|---|
| typed | `Chr$`, `ChrW$`, `Command$`, `CurDir$`, `Dir`, `Dir$`, `Environ$`, `Error$`, `FormatCurrency`, `InStrB`, `LTrim$`, `MonthName`, `ObjPtr`, `Oct$`, `RTrim$`, `Space$`, `Str$`, `StrComp`, `TypeName`, `UCase$`, `VBA.IsNull`, `WeekdayName` |
| a Variant | `CurDir`, `DateValue`, `Environ`, `Error`, `Partition`, `TimeValue`, `VBA.Len`, `VBA.Mid` |
| **a Variant** | **an element read straight from a result:** `Split(t)(0)`, `Filter(...)(0)`, `Array(l)(0)` |

- **`MonthName`, `WeekdayName` and `Error`** couldn't be told apart before. `MonthName` and `WeekdayName` are typed, `Error` is a Variant.
- **`VBA.Len(t)` is a Variant, where `Len(t)` is typed.** `Len` of a Variant is one too, so with `VBA.` in front the String seems to be handed over as a Variant. That's reasoned from two rows, not a rule I'd defend.

**Native code agrees on every expression's kind.** In 7 rows a Byte beside a Boolean compares differently there, typed variable and expression alike.

**What it changes,** in lines a program could have:

| | |
|---|---|
| `Select Case Split("12;x", ";")(0)`, `Case Is < 9` | Else: a Variant's text is above every number |
| `Select Case Split("9 1")(0)`, `Case 9` | the Case |
| `Select Case f And 4`, `f` 6, `Case "1" To "9"` | the Case |
| `Select Case f ^ 2`, `f` 3, `Case Is > "5"` | the Case |
| `Select Case a And b`, both True, `Case Is < 0` | the Case |
| `Select Case v Like "a*"`, `v` a Variant "abc", `Case 1` | Else |

**Not measured:** a user's own operators on a UserControl's or a class's default member; `Decimal`.
