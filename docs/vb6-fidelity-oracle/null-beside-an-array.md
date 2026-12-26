## Null beside an array is error 13 (2026-12-25, `/make`, native and p-code, SP6)

**The probe.** VB6 SP6 `/make`, run on the Win10 guest on 2026-12-25 (hexide-vb6): 320 rows, 20 operators, on both sides. Null stands as itself and in a Variant; the array comes from `Array(1, 2)`, `Array()`, `Split`, a Function, a Variant and a Long array in a Variant. Native code and p-code agree.

**Every operator raises 13, "Type mismatch", when one side is an array and the other is Null.** That's `+ - * / \ Mod ^ &`, `= <> < > <= >=`, `And Or Xor Eqv Imp` and `Like`.

So Null doesn't go before the array here, as it goes before a number or text, where the result is Null. (discriminating: `Null + Array(1, 2)` is 13 and `Null + 1` Null)

**HexIDE** at `6b3fbd8ec` gives Null for all of them but `&`, `And`, `Or`, `Xor` and `Imp`, where it raises 13.
