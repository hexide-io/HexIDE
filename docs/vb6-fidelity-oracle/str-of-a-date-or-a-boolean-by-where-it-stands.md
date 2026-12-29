## `Str` of a Date or a Boolean: a space for a variable, none for anything else (2026-12-26, `/make`, native and p-code, SP6)

**The question.** `Str` of a Date variable starts with a space (the page `typed-variables-over-the-built-ins.md`), and `Str(CDate(…))` doesn't. Where's the line: what about a Type's field, an array's element, a property, a constant?

**The probe.** 306 rows: `Str` and `Str$` of three Dates, both Booleans and four other values, each standing in 17 places. VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run on the Win10 guest, unelevated, on 2026-12-26 (hexide-vb6). The two builds gave the same. Dates are in en-GB.

| | Date, Boolean |
|---|---|
| a variable, a module's, `Module1.x`, a Type's field, an array's element, fixed or dynamic, a field of a Type in an array | **`[ 02/01/2000]`, `[ True]`, `[ False]`** |
| a class's Public field or its property, early or late bound; a Function; a Variant; a Variant's element; a constant; a literal; `CDate(…)`, `CBool(…)`; **`(d)` in parentheses** | `[02/01/2000]`, `[True]`, `[False]` |

- **So it's the variable's own storage that brings the space,** wherever it lies. (discriminating: `Str(d)` against `Str((d))`; a Type's field against a class's)
- A Long, a Currency and a String `"5"` have the space in all 17 places, and -5 has none.

**Not measured:** a ByRef parameter `As Date`; `Str` of Null.
