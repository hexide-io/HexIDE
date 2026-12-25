## A Collection's item by bang or by index, and what may follow it (2026-12-25, #8821, #8369, `/make`, native and p-code, SP6)

**The question.** `rs!Name.Value` is everyday code. What may follow the field when the bang starts the expression inside a `With`, as in `!Name.Value`? And does an index reach a Collection that is a class's variable, as in `basket.Items("A")`?

**The probe.** VB6 SP6 `/make`, each EXE run on the Win10 guest on 2026-12-25 (hexide-vb6), each row alone under `On Error Resume Next`. Native code and p-code gave the same in every row. `c` is a Collection with the items `A` 5, `B` "x",
`Total` 2.5, `Next` 7, `a b` 3, `Loop` 4, `Sub` (a Collection whose `A` is 11) and `Obj` (a class with `N As Long`, 6, and `Kid As Collection`).

**Inside `With c`:**

| | Gives |
|---|---|
| `r = !Obj.N`, `r = (!Obj.N)`, `r = ![Obj].N`, `r = .Item("Obj").N` | 6 |
| `r = 1 + !Obj.N`, `r = Not !Obj.N` | 7, -7 |
| `r = !Obj.Kid.Count` | 6 |
| `r = !Sub!A & "y"`, `r = !Sub.Item("A")`, `r = !Sub(1)` | "11y", 11, 11 |
| `r = Two(1, !Obj.N)`, a Function's second argument | "<1,6>" |
| `!Obj.N = 9` | writes it: `c!Obj.N` is 9 |
| `With !Obj`, and `.N` inside it | 6 |
| `r = !A.N`, where `A` is a number | error 424 |
| `r = !Obj .N`, with a space before the dot | won't compile: "Syntax error" |
| `r = (!Obj).N` | won't compile: "Syntax error" |

- **What starts with a bang goes on like any other expression:** a dot, another bang, or an index in parentheses. It stands wherever an expression can, `If`, `Select Case`, `For`'s end and an argument included. (scope: 28 rows)
- Names that are keywords need no brackets after a bang: `!Loop`, `!Next` and `!Sub`. `![a b]` needs them for its space.

**An index on a class's own Collection.** `h` is declared as a class with `Public Kid As Collection` and `Public V As Variant`, and both hold a Collection like `c`:

| | Gives |
|---|---|
| `r = h.Kid("A")`, `r = h.Kid(1)`, `r = h.Kid.Item("A")`, `r = h.Kid!A` | 5 |
| `r = h.Kid(i + 1)` with `i` 3 | 7 |
| `r = h.V("A")`, `r = h.V(1)` | 5 |
| **`r = vh.Kid("A")`, with `h` in a Variant** | **5** |
| `With h`, and `r = .Kid("A")` | 5 |
| `r = h.Me2.Kid("A")`, `r = Hd.Kid("A")`, `r = Hd().Kid("A")`, through Functions that return the class | 5 |
| `r = h.Kid("Obj").N`; `h.Kid("Obj").N = 9` | 6; writes it |
| `r = h.Kid("Sub")("A")`, `r = h.Kid("Sub")!A` | 11 |
| `r = c!Obj.Kid("A")` | 11 |
| `r = h.Kid("zz")` | error 5 |
| `r = Module1.gC("A")`, a module's Public Collection with the module's name in front | 5 |

- **The index goes to the Collection the variable holds, early bound and late bound alike.** An array in such a variable is different: late bound it's error 451 (#1435). (discriminating: `vh.Kid("A")`; rules out 451 for every index on a
  late-bound variable)

**HexIDE,** 0.11.0 and `6b3fbd8ec`: a dot or a second bang after a leading bang is a syntax error (#8821). `h.Kid("A")` and its like end the program (#8369), and `Module1.gC("A")` raises 450.

**Not measured:** an ADO or DAO recordset in place of the Collection; `!Obj.N` with a line break after the dot.
