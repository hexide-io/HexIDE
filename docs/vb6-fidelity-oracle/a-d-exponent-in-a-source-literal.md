## A D exponent in a source literal (2026-10-23, #1611)

**The question.** Does vb6.exe compile a `D` exponent in a numeric literal, as in `2.5D2` or `1D3`? If so, with what type
and value? Run-time conversion reads one: `CDbl("1D3")` and `Val` were measured earlier. HexIDE's grammars did not. The
language server's lexed one in a decimal literal only, and the interpreter's in neither, so `x = 1D3` failed to load. A
first draft of #781 extended the interpreter's grammar from an unmeasured brief, and it was taken out in review (#1610).

**The probe.** One `/make` project per literal, each logging `TypeName` and `CStr` of it, built native and p-code with
vb6.exe 6.00.8176 (the release build) and run on the MSVBVM60 6.00.9848 (SP6) runtime, en-GB. Every project was a `.bas`
written outside the IDE. There were two batches:
1. 21 projects: 17 literals, a `Const`, a `#Const`, an `#If`, and a variable named `D2`.
2. 15 edge cases, beside their E forms.

Native and p-code agreed on every row.

**Result: D is E.** Every row with D gave what the same row with E gives, a refusal included.

| Literal | vb6.exe |
|---|---|
| `2.5D2`, `1D3`, `1d3`, `1D+3`, `1e3` | Double: 250, 1000, 1000, 1000, 1000 |
| `1.5D-2`, `.5D1`, `5.D1` | Double: 0.015, 5, 50 |
| `1D300`, `1D-400`, `-1D3` | Double: 1E+300, 0, -1000 |
| `1D3!`, `1D3#`, `1D3@` | Single 1000, Double 1000, Currency 1000 |
| `Const K = 1D3` | Double 1000 |
| `Const KS! = 2.5D2` | Single 250 |
| `#Const K = 1D3`, then `#If K = 1000` | true |
| `#If 2.5D2 = 250` | true |
| a variable `D2` holding 7, then `1 + D2` | 8 |

**Refused, each "Syntax error":**
- an exponent with an Integer or Long suffix: `1D3%`, `1D3&`, `1E3%` and `1E3&`;
- a value beyond its type: `1D400` and `1E400` for a Double, `1D39!` and `1E39!` for a Single, `1D20@` and `1E20@` for
  a Currency;
- two exponents, as in `1D2D2`;
- an exponent with no digits: `1D`, `1.5D`, `1D-`, and `1 D3`.

A value below its type's range is not refused: `1D-400` and `1E-400` are each 0.

Not measured: what the IDE's pretty-lister rewrites `1D3` to when it loads a file, since that needs the guest's console.
`/make` compiles the file as it was written.

### In HexIDE (#1611)

- **Both lexers take `D` or `d` wherever they take `E`.** That is the interpreter's `INTEGERLITERAL` and `DOUBLELITERAL`,
  and the language server's `INTEGERLITERAL`, whose `DOUBLELITERAL` had it already (grammar fix 5). A `.frx` offset such
  as `:0D2C` is unaffected: `FRX_OFFSET` takes its colon too, so it is the longer match.
- **`ExpressionExecutor.ExponentAsE`** reads the marker as E for every reader of a literal, the Enum fold in `PrePass`
  included.
- **The refusals were HexIDE's divergence for E too, and are fixed with D.** `1E3%` stopped the program with a .NET
  `FormatException`, and `1E3&` was the Long 1000. `1E400` and `1E39!` were infinity, and `1E20@` was a Currency beyond
  Currency's range. Each is now vb6.exe's "Syntax error", raised as a compile error where the literal is read. A literal
  below its type's range is still not refused. Not measured: whether a long string of digits with no exponent, beyond
  its type, is refused the same way. HexIDE refuses any literal whose value .NET reads as infinity, and any Currency
  beyond Currency's range.
- **`DExponentLiteralTests`** checks each accepted literal's type and value against vb6.exe's line, and that each refused
  one is refused. `DExponentLiteralGrammarTests` checks the language server's diagnostics.
- **Divergences kept, each filed:**
  - `5.D1` is a literal ending in its point, which neither grammar parses (#1615);
  - `Const KS! = 2.5D2` stops as the module loads, since a `Const` with a type character is not implemented (#1614);
  - `1D`, `1.5D`, `1D-` and `1 D3` are refused in the parser's words, not as "Syntax error".

## A signed exponent, and a lowercase e (2026-11-21, #482, SP6)

**The question.** Does vb6.exe compile an exponent with a sign on a mantissa with no decimal point, as in `1E+30`? If
so, what type does it get? The bundled language server reports `1E+30` as a syntax error (#482). Its lexer takes a sign
in an exponent only after a decimal point. The rows above had `1D+3`, but no `E` form with a sign, and no suffix after
a signed exponent.

**The probe.** One `/make` project per literal, the same shape as above: a `.bas` written outside the IDE whose
`Sub Main` assigns the literal to a Variant and logs `TypeName` and `CStr` of it. Each was built native and p-code with
VB6.EXE 6.00.9782 (SP6) and run on MSVBVM60 6.00.9848, en-GB, on a clone of the oracle guest. 25 projects. Native and
p-code agreed on every row.

| Literal | vb6.exe |
|---|---|
| `1E+30`, `1e+30`, `1D+30`, `1d+30` | Double, 1E+30 |
| `-1E+30` | Double, -1E+30 |
| `1E+30#` | Double, 1E+30 |
| `1E+30!` | Single, 1E+30 |
| `1E-30`, `1e-3` | Double: 1E-30, 0.001 |
| `1E+3`, `12E+2` | Double: 1000, 1200 |
| `1E+38!` | Single, 1E+38 |
| `1E+308` | Double, 1E+308 |
| `1E-400`, `0E+0` | Double, 0 |
| `Const K = 1E+30`, then `K` | Double, 1E+30 |
| `Const K! = 1E+30`, then `K` | Single, 1E+30 |
| `#Const K = 1E+3`, then `#If K = 1000` | true |

**Refused, each "Syntax error" on the literal's line:**
- a value beyond its type: `1E+30@` for a Currency, `1E+39!` for a Single and `1E+309` for a Double;
- an Integer or Long suffix: `1E+3%` and `1E+3&`;
- a sign with no digits after it: `1E+`;
- two exponents: `1E+30E+2`.

**Readings:**
- **The sign changes nothing.** Each row gives what the unsigned rows above give. `E` or `D`, in either case, makes a
  Double unless a `!` or `@` suffix makes it a Single or a Currency. A bare `E` doesn't make a Single.
- **Every refusal with a sign matches one without:** `1E3%`, `1E400`, `1E39!`, `1E20@`, `1D2D2` and `1D-` above.

**In HexIDE.** The language server's `INTEGERLITERAL`
(`LspServer/HexIDE.VbLspServer/Grammar/VisualBasic6Lexer.g4:541` on main `3f3ad5742`, read, not run) takes
`('E' | 'D') INTEGERLITERAL`, which has no sign. So `1E+30` is still its syntax error. #482 tracks the fix.

### A Currency suffix after a signed exponent (2026-11-21, #482, SP6)

The section above's only `@` row with a sign was refused, because `1E+30` is beyond Currency's range. So its reading
that `@` makes a Currency had no accepted signed row behind it. Three more `/make` projects, the same shape, on the
oracle guest. VB6.EXE 6.00.9782 (SP6), MSVBVM60 6.00.9848, en-GB, native and p-code agreeing:

| Literal | vb6.exe |
|---|---|
| `1E+3@` | Currency, 1000 |
| `1D+3@` | Currency, 1000 |
| `1E-3@` | Currency, 0.001 |

So a signed exponent with `@` makes a Currency, as `1D3@` does above.

### A Currency literal past the largest Currency (2026-12-23, #7914, `/make`, native and p-code, SP6)

**The probe.** Each literal in a program of its own. Both builds logged the same.

| Source | VB6 |
|---|---|
| `v = 1E+14@` | the Currency 100000000000000 |
| `v = 1E+15@`, `v = 1E+30@`, `v = 1D30@`, `v = 1.5E+30@`, `v = -1E+30@` | "Syntax error" |
| `v = 1000000000000000000000000000000@`, a 1 and thirty zeros | "Syntax error" |
| `Const K@ = 1E+30@` | **"Expected: expression"** |

The `Const` was expected to say what the others say. It doesn't, and no rule here explains why.
