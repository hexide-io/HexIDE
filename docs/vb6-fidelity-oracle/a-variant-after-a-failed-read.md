# What a Variant holds after a failed read of an object's value

## After `r = x` failed, by where x comes from (2026-12-26, #8992, `/make`, native and p-code, SP6)

**The question.** `r` is a Variant holding "none", and x gives an object without a default member, or Nothing. The statement raises 438 or 91. What does `r` hold then?
[Earlier rows](collection.md) had it Empty after `New X` and a Function's result, and unchanged after a variable. HexIDE left the value in it for every other source.

| `r` afterwards | x |
|---|---|
| **Empty** | a call: `MakeQ()`, `MakeQ`, `M.MakeQ()`, one As Object or As Variant, and one that returns Nothing (91); an object's member, early- and late-bound: `k.Child`, a Public variable, `k.Make`, `k.Make()`, a Property Get, and `.Child` in a `With`; a Collection's item: `c(1)`, `c("k")`, `c.Item(1)`, and one that is Nothing (91); `Array(q)(0)`, `IIf(True, q, 0)`, `Choose(1, q)`; a library object: `Screen`, and `Forms`, which is 450. The same with a module's name in front, `M2.gk.Child` and `M2.gc(1)` |
| **"none", unchanged** | a variable, also a Variant holding the object; a record's field, `u.F` and `u.T.F`, and one that is Nothing (91); an array's element, `a(1)`, `va(0)` and `u.A(0)`; each of them in another module too, `M2.gq`, `M2.gr.F`, `M2.ga(0)`; anything in parentheses, `(q)` and also `(MakeQ())`; `CVar(q)` |

**So it's Empty where VB6 has the object in a temporary, and unchanged where it reads a place that the program keeps it in.** A Collection's item and an object's Public variable count as the first.

**What takes the value decides too.** With `k.Child` on the right:

| On the left, holding "none" | Afterwards |
|---|---|
| a Variant variable, a record's Variant field, an element of a Variant array, also as `M2.gv`, `M2.gr.V` and `M2.gx(1)` | Empty |
| a Variant parameter, ByVal or ByRef, and then the caller's Variant too; a Variant Function's own name | Empty |
| a ByRef Variant parameter that shares a Long, a String, an object, an element of a `Long()`, or a whole array of the caller's | unchanged |
| a ParamArray's element, `a(0)`, whatever the caller gave, a Variant too | unchanged |
| the same handed on to another ByRef parameter, `Take a(0)` with a ParamArray's `a(0)` included | what the first caller has: its Variant is Empty, and anything else is unchanged |
| a Variant that holds an array of its own, `Array(1, 2)`, directly and through a ByRef parameter | Empty |
| an object's Public Variant, `k.PV` | unchanged |
| a String or a Long | unchanged |

- **An index outside the array comes first:** `va(9) = k.Child` and `da(0) = k.Child`, da without elements, are 9, a ParamArray's `a(5)` beyond its end too, and `va("x") = k.Child` is 13. The array keeps what it has. Into a `Long()`, `la(9) = k.Child` is 438.
- **The index's own code runs once:** `va(Side()) = k.Child`.

**A default member whose own code fails** is the same as none. With `Err.Raise` of 91, 438, 450, 5 and 13 in the default Property Get, `r` is Empty after `r = k.F`, `r = MakeF()`, `r = c(1)` and `r = k.GetF`, and
unchanged after `r = f` and `r = fa(0)`.

**An object in a record or an element has members too,** and what they give is a temporary: `r` is Empty after `u.k.Child`, `u.k.Make()`, `u.c(1)`, `u.ka(0).Child`, `w.u.k.Child`, `ka(0).Child`, `va(0).Child` and
`M2.gu.k.Child`, and `.k.Child` in a `With u`. After `w.u.F`, a field of a record in a record, it's unchanged.

**A class's own method** does the same as a module's with a ByRef and with a ByVal Variant parameter.

**Overturned:** HexIDE's first version of this rule emptied whatever stood on the left. A Long shared by a ParamArray became 0, and a String "". VB6 keeps every one of them.

**Not run:** a control's property on the right, `Me`, `c!k`, a record that a Function returns, `F().V`, and a variable of a class's own code on the left.
