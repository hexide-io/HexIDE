## `Select Case` matching — the coercion rule (2026-09-03)

Having found that `Select Case` matching was the real defect, the rule itself had to be measured before it
could be widened. 30 cases; the result is a single rule with one genuinely surprising consequence.

> **VB6 coerces the CASE EXPRESSION to the SELECTOR's runtime type, then compares.**

> **Corrected 2026-10-13, #839's review round two:** for a selector with a FIXED type only, a declared
> variable, a literal, a typed Function, parameter, field or array element, or an expression of those. Every
> selector measured here was declared, apart from an unassigned Variant, so the rule was written for every
> selector. A Variant selector holding a value converts nothing: a Variant 2 does not match `Case 1.7`, and a
> Variant 1 does not match `Case "1.0"`. See *A typed selector and a Variant one*.

It does *not* compare numerically, and it is not symmetric. Two measurements settle it, and they disagree
with each other under any numeric reading:

| | VB6 |
|---|---|
| `Dim s As String : s = "1.0"` … `Case 1` | **ELSE** — `CStr(1)` is `"1"`, which is not `"1.0"` |
| `Dim s As String : s = "01"` … `Case 1` | **ELSE** — same reason |
| `Dim n As Long : n = 1` … `Case "1.0"` | **MATCH** — `CLng("1.0")` is 1 |
| `Dim n As Long : n = 2` … `Case 1.7` | **MATCH** — `CLng(1.7)` is 2 |

That last row is the one that pins the rule inside the numeric family: a numeric comparison of 2 against 1.7
is not equal, and VB6 matches anyway.

Everything else follows from it and was confirmed rather than assumed: a `Long` selector matches a bare
Integer literal; an `Integer` selector matches `1&`; `Double`, `Currency`, `Date` and `Boolean` selectors all
participate (`True` matches `Case -1`, a Date of serial 2 matches `Case 2`); an unassigned Variant matches
`Case 0`; the first of two matching arms wins; and a selector that is an *expression* is judged on its
runtime type, not its declared one. (**Corrected 2026-10-13:** an expression's type is fixed when its operands'
are, as `i + 1` is with a declared `i`, and a Variant when one is a Variant, as `v + 1` is; a Variant one
converts nothing. See *A typed selector and a Variant one*.)

### A failed coercion RAISES — it is not a non-match

| | VB6 |
|---|---|
| `Dim n As Integer` … `Case 40000` | **Err 6** (Overflow) — `CInt(40000)` cannot succeed |
| `Dim n As Long` … `Case "abc"` | **Err 13** (Type mismatch) |
| `Dim s As String` … `Case 40000` | **Err 0**, prints `ELSE` — `CStr` cannot fail, so this direction never raises |

Both of the raising cases were first observed as **`hung`** by the capture harness: a compiled exe with an
unhandled runtime error puts up a modal and waits, and the harness killed it. For programs this small,
"hung" *is* "raised". `On Error Resume Next` then converted the modal into an observable `Err.Number`.

A caveat recorded because it is easy to misread as a rule: under `On Error Resume Next` both raising cases
also print `MATCH`, because VB6 resumes **into the matched arm's body**. That is a resume-point behaviour,
not evidence that the arm matched — the unhandled form of the same program raises and stops.

### The rule is already implemented — under another name

`VbNumeric.CoerceOnStore` is this rule exactly, and was written and oracle-verified for coercion **on store**
(`Dim i As Integer : i = "12"`). String target takes anything and never fails; a numeric target parses
strings with Err 13 on garbage, rounds half-to-even, and range-checks with Err 6. Every measurement above
falls out of it. **VB6's coercion-on-store and its `Select Case` comparison are one rule**, which is why the
fix reuses it rather than restating it.

### The trap: `=` is a DIFFERENT rule

| | VB6 |
|---|---|
| `Select Case "1.0"` … `Case 1` | **does not match** |
| `If "1.0" = 1 Then` | **True** |
| `If "1" = 1 Then` | **True** |

The obvious tidy-up — give `Select Case` and `=` one shared comparison helper — is therefore wrong, and it
was the first thing suggested. The `=` operator compares numerically after coercing a String operand to a
number; `Select Case` coerces toward the selector. They agree on `"1"` and disagree on `"1.0"`, so a single
probe would have "confirmed" the wrong rule.

This also exposed a **separate defect**: HexIDE raises Type mismatch for `"1" = 1`, because
`ExpressionExecutor.GetTwoValuesSameTypesOrNull` has no String/numeric path and falls through to its throw.
VB6 says True. Filed separately — it is not a `Select Case` bug and must not be fixed by the same code. **Fixed since, by #211:** `"1" = 1` is True.

### When working out the value raises an error, under On Error Resume Next (2026-12-23, #8129, `/make`, native and p-code, SP6)

**The probe.** Nine expressions from a set of 900 made at random, each with one `Case` and a `Case Else`, under `On Error Resume Next`. Both builds were
recorded as the same, which the second run below overturned: these rows are native code's.

| `Select Case` | `Case` | Error | Runs |
|---|---|---|---|
| `CSng(0.1) \ 0.1` | `0.1` | 11 | the Case |
| `"10" \ CVar(s)`, `s` a Single 0.1 | `Is < 5.00004` | 11 | the Case |
| `(vc Mod 0.1) * d` | `Is < 5.00004` | 11 | the Case |
| `(b & 0.1) / 5.5`, `b` a Boolean | `Is < 0.1` | 13 | the Case |
| `vd \ 0.1`, `vd` a Variant holding a Double | `0.1` | 11 | Else |
| `vb \ s`, `vb` a Variant holding True | `True` | 11 | Else |
| `vc \ s`, `vc` a Variant holding a Currency | `0.1` | 11 | Else |
| `s Mod ve`, `ve` never assigned | a Variant holding "10" | 11 | Else |
| `(vb & 5.5) / Abs(vi)` | `True` | 13 | Else |

**So native code doesn't skip the block, and p-code does.** That the two builds logged the same here was wrong. Measured again on 2026-12-25 with 23
expressions that raise 5, 6, 9, 11 or 13, 15 blocks of Cases each, and each block with its Cases' lines on their own and after a colon:

| 690 blocks | Native code | p-code |
|---|---|---|
| a Case, or the `Case Else`, ran | 524 | **0** |
| `Select Case 1 \ z`, `z` a Long 0, `Case 0.1`, `Case Else` | the Case | neither, `Err` 11 |
| the same, `Case Else` alone | neither | neither |
| `Select Case vd \ 0.1`, `vd` a Variant, `Case 0`, `Case Else` | the Case | neither |

As p-code the error leaves the whole block, and the line after `End Select` runs next. HexIDE matches p-code, so it's right as it is
([#8129](https://github.com/hexide-io/HexIDE/issues/8129)). No rule is offered for native code: `Case 0` and a `Case Else` alone don't run after a
Long's error there, while `Case 0.1` does.

**On one line it's different** (2026-12-26). The nine at the top fit that row, where both builds do the same, so for them the first reading may have been right. Thirteen expressions that raise an error, six lists of Cases and seven layouts, 546 blocks, native and p-code. Run on the Win10 guest on 2026-12-25 (hexide-vb6).

| Layout, under `On Error Resume Next` | p-code | native |
|---|---|---|
| over several lines | **no Case runs, no `Case Else` either;** on after `End Select` | on to the Cases |
| each `Case` and its body on one line, the first `Case` on the `Select Case` line, or all but `End Select` on one line | the same | on to the Cases |
| **the whole block on one line,** `End Select` included, also with a statement before or behind it | **on to the Cases** | on to the Cases |

(discriminating: `Select Case 1 \ z: Case 0: … : Case Else: … : End Select` runs `Case 0`, and with a line break before `End Select` nothing; rules out both "the block is skipped" and "VB6 goes on to the Cases")

**What goes on to the Cases there is the value as it started:** 0 for a typed expression, so `Case 0`, `Case 0.1` (0 as a Long) and `Case Empty` run; Empty for one with a Variant in it. `1 / z` is an infinite Double, so only `Case Else` runs.

HexIDE 0.12.0 leaves the block in every layout. That's right for the first two rows and wrong for the third ([#8952](https://github.com/hexide-io/HexIDE/issues/8952)).
