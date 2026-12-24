## The order a statement evaluates its parts in (2026-12-24, #8271)

When the parts of a statement have side effects, their order decides the result. 90 statements, each in a procedure of its own, native code
and p-code on SP6. Every part is a function that logs a number and gives it back, so the log is the order: `I(k)` gives the Long k, `B(k)`
a Boolean, `O(k)` a new object `As Holder` and `OL(k)` one `As Object`. A letter is a member that ran: `g`, `l` and `s` a `Property Get`, `Let`
and `Set`, `m` a Sub, `f` a Function. `a` and `g` are Long arrays, `va` a Variant holding an array and `v` one holding arrays, `u` an array of a
Type, `sa` of Strings, `oa` of objects, `c` a Collection, `s` a String and `n` a module's Long, 1 at the start. `Bump` adds one to its `ByRef` argument.

| The statement | p-code | Native | After it |
|---|---|---|---|
| `x = I(1) + I(2)` | 12 | the same | x = 3 |
| `x = I(1) - I(2) * I(3)` | 123 | the same | x = -5 |
| `x = (I(1) + I(2)) * I(3)` | 123 | the same | x = 9 |
| `x = I(1) & I(2) & I(3)` | 123 | the same | x = 123 |
| `x = I(1) ^ I(2)` | 21 | the same | x = 1 |
| `x = I(1) = I(2)` | 12 | the same | x = False |
| `x = I(1) < I(2) And I(3) < I(4)` | 1234 | the same | x = True |
| `x = B(1) And B(2)` | 12 | the same | x = True |
| `x = B(1) Or B(2)` | 12 | the same | x = True |
| `x = Not B(1) Imp B(2)` | 12 | the same | x = True |
| `x = a(I(1)) + a(I(2))` | 12 | the same | x = 3 |
| `x = g(I(1), I(2))` | 12 | the same | x = 0 |
| `x = v(I(1))(I(2))` | 21 | the same | x = 2 |
| `a(I(1)) = I(2)` | 21 | 12 |  |
| `a(I(1)) = a(I(2)) + I(3)` | 231 | 213 |  |
| `g(I(1), I(2)) = I(3)` | 312 | 123 |  |
| `g(I(1), I(2)) = g(I(3), I(4))` | 3412 | the same |  |
| `va(I(1)) = I(2)` | 12 | the same |  |
| `v(I(1)) = I(2)` | 12 | the same |  |
| `u(I(1)).N = I(2)` | 21 | 12 |  |
| `u(I(1)).N = u(I(2)).N` | 21 | the same |  |
| `u(I(1)).A(I(2)) = I(3)` | 321 | 123 |  |
| `u(I(1)) = u(I(2))` | 21 | the same |  |
| `sa(I(1)) = CStr(I(2))` | 21 | 12 |  |
| `Set oa(I(1)) = O(2)` | 21 | 12 |  |
| `O(1).Fld = I(2)` | 21 | 12 |  |
| `O(1).S = I(2)` | 21l | 12l |  |
| `O(1).P(I(2)) = I(3)` | 321l | 132l |  |
| `O(1).P(I(2)) = O(3).P(I(4))` | 43g21l | 134g2l |  |
| `O(1).Q(I(2), I(3)) = I(4)` | 2341l | 2314l |  |
| `Set O(1).P(I(2)) = O(3)` | 321s | 132s |  |
| `Set O(1).Obj = O(2)` | 21 | 12 |  |
| `OL(1).Fld = I(2)` | 21 | the same |  |
| `OL(1).S = I(2)` | 21l | the same |  |
| `OL(1).P(I(2)) = I(3)` | 231l | the same |  |
| `OL(1).Q(I(2), I(3)) = I(4)` | 2341l | the same |  |
| `Set OL(1).P(I(2)) = O(3)` | 231s | the same |  |
| `O(1).M2 I(2), I(3)` | 231m | 213m |  |
| `OL(1).M2 I(2), I(3)` | 231m | the same |  |
| `OL(1).M2 b:=I(2), a:=I(3)` | 231m | the same |  |
| `O(1).M2 b:=I(2), a:=I(3)` | 321m | 312m |  |
| `O(1).Me1(I(2)).S = I(3)` | 321fl | 12f3l |  |
| `O(1).Me1(I(2)).P(I(3)) = I(4)` | 4321fl | 12f43l |  |
| `O(1).Me1(I(2)).M2 I(3), I(4)` | 3241fm | 321f4m |  |
| `x = O(1).S + O(2).S` | 1g2g | the same | x = 0 |
| `Two I(1), I(2)` | 12[1,2] | the same |  |
| `Two b:=I(1), a:=I(2)` | 21[2,1] | the same |  |
| `TwoR I(1), I(2)` | 12m | the same |  |
| `TwoR a(I(1)), a(I(2))` | 12m | the same |  |
| `x = F2(I(1), F2(I(2), I(3)))` | 123ff | the same | x = 6 |
| `PA I(1), I(2), I(3)` | 123m | the same |  |
| `c.Add I(1), CStr(I(2))` | 12 | the same |  |
| `x = c(I(1))` | 1 | the same | error 438 |
| `c(I(1)).Fld = I(2)` | 21 | the same |  |
| `Mid$(s, I(1), I(2)) = CStr(I(3))` | 123 | the same |  |
| `Mid$(sa(I(1)), I(2), I(3)) = CStr(I(4))` | 1234 | the same |  |
| `LSet sa(I(1)) = CStr(I(2))` | 21 | 12 |  |
| `Swap2 a(I(1)), I(2)` | 12m | the same |  |
| `ReDim da(I(1) To I(2), I(3) To I(4))` | 1234 | the same |  |
| `For n = I(1) To I(2) Step I(3): Next` | 123 | 231 |  |
| `For n = I(3) To I(1) Step -I(1): Next` | 311 | 113 |  |
| `Select Case I(2): Case I(1), I(2), I(3): End Select` | 212 | the same |  |
| `Select Case I(3): Case I(1) To I(2), Is > I(4), I(3): End Select` | 31243 | the same |  |
| `If B(0) Or B(1) Then x = I(2) Else x = I(3)` | 012 | the same | x = 2 |
| `x = IIf(B(1), I(2), I(3))` | 123 | the same | x = 2 |
| `x = Choose(I(2), I(1), I(3))` | 213 | the same | x = 3 |
| `x = Switch(B(0), I(1), B(1), I(2), B(1), I(3))` | 011213 | the same | x = 2 |
| `x = Array(I(1), I(2), I(3))` | 123 | the same |  |
| `x = DateSerial(I(1), I(2), I(3))` | 123 | the same | x = 03/02/2001 |
| `x = InStr(I(1), CStr(I(2)), CStr(I(3)))` | 123 | the same | x = 0 |
| `x = Replace(CStr(I(1)), CStr(I(2)), CStr(I(3)))` | 123 | the same | x = 1 |
| `x = String$(I(1), CStr(I(2)))` | 12 | the same | x = 2 |
| `x = Mid$(CStr(I(1)), I(2), I(3))` | 123 | the same |  |
| `x = TypeName(O(1)) & TypeName(O(2))` | 12 | the same | x = HolderHolder |
| `x = O(1) Is O(2)` | 12 | 21 | x = False |
| `With O(1): .S = I(2): .P(I(3)) = I(4): End With` | 12l43l | the same |  |
| `With u(I(1)): .N = I(2): End With` | 12 | the same |  |
| `CallByName O(1), CStr(I(2)), VbLet, I(3)` | 123 | the same | error 438 |
| `Error I(1)` | 1 | the same | error 1 |
| `Err.Raise I(1), CStr(I(2)), CStr(I(3))` | 123 | the same | error 1 |
| `x = Module1.I(1) + Probe.I(2)` | 12 | the same | x = 3 |
| `a(a(I(1))) = I(2)` | 21 | 12 |  |
| `a(n) = Bump(n)` |  | the same | a(1) to a(3) 1, 2, 3; n 2 (native a(1) to a(3) 2, 2, 3; n 2) |
| `a(Bump(n)) = n` |  | the same | a(1) to a(3) 1, 1, 3; n 2 (native a(1) to a(3) 1, 2, 3; n 2) |
| `x = n + Bump(n)` |  | the same | x = 3; a(1) to a(3) 1, 2, 3; n 2 |
| `x = Bump(n) + n` |  | the same | x = 4; a(1) to a(3) 1, 2, 3; n 2 |
| `x = n * 10 + Bump(n) * 100 + n * 1000` |  | the same | x = 2210; a(1) to a(3) 1, 2, 3; n 2 |
| `Two n, Bump(n)` | [2,2] | the same | a(1) to a(3) 1, 2, 3; n 2 |
| `Two Bump(n), n` | [2,2] | the same | a(1) to a(3) 1, 2, 3; n 2 |
| `x = n & Bump(n) & n` |  | the same | x = 122; a(1) to a(3) 1, 2, 3; n 2 |

- **Native code and p-code differ in 24 of the 90.** Most are assignments: p-code evaluates the value first, native code the target's
  indexes. HexIDE follows p-code.
- **A Variant's array is the exception.** `va(i) = v` evaluates the index first in both.
- **`^` takes its right-hand side first.** The other operators here go left to right: `+`, `-`, `*`, `&`, `=`, `<`, `And`, `Or` and `Imp`. That's with
  Longs, as here; with Doubles most of them don't (see below).
- **A call's positional arguments go in the order written,** and in p-code the object they're for comes after them.
- **`Two n, Bump(n)` passes 2 and 2,** with both parameters `ByVal As Variant`: the variable is read as the call is made, after `Bump` has changed
  it. In `x = n + Bump(n)` it's read in its turn.
- **No rule I'd defend covers the rest.** `O(1).Q(I(2), I(3)) = I(4)` is 2341 in p-code where `O(1).P(I(2)) = I(3)` is 321, and named arguments
  go one way early-bound and another late-bound.

### When an argument that calls nothing is read (2026-12-24, #8271, `/make`, native and p-code, SP6)

**The probe.** Each call has the shape `Call(x, Bump(x))`, where `x` is 1 and `Bump` adds one to it and gives the result back. So the first argument
is 1 if it's read in its turn, and 2 if it's read when the rest have run. Eighteen ways of writing `x`, in 22 kinds of call.

| The call | a variable, a typed array's element, a Type's field | an element of a Variant's array | `(l)`, `l + 0`, `CLng(l)` | an object's field or property |
|---|---|---|---|---|
| ByVal Variant | 2 | 1 | 2 | 1 |
| ByVal Long | 2 | 1 | 2 | 1 |
| ByVal Double | 2 | 1 | 2 | 1 |
| ByVal String | 2 | 1 | 2 | 1 |
| untyped (ByRef) | 2 | 2 | 2 | 1 |
| early method, ByVal Variant | 2 | 1 | 2 | 1 |
| late method, ByVal Variant | 2 | 2 | 1 | 1 |
| late method, ByVal Long | 2 | 2 | 1 | 1 |
| ParamArray | 2 | 2 | 1 | 1 |
| Function result | 2 | 1 | 2 | 1 |
| Array() | 2 | 2 | 1 | 1 |
| Collection.Add | 2 | 2 | 2 | 1 |
| IIf | 2 | 2 | 2 | 2 |
| IIf after | 2 | 2 | 2 | 1 |
| Choose | 2 | 2 | 1 | 1 |
| Replace | 2 | 1 | 2 | 1 |
| String + & | 1 (native: 2 for local Variant and module Variant) | 1 (native: 2 for Variant element) | 1 | 1 |
| Join of Array | 2 | 2 | 1 | 1 |
| CallByName | 2 | a meaningless number | 2 | 1 |
| RaiseEvent | 2 | 1 | 2 | 1 |
| g(i, j) | 1 | 1 | 1 | 1 |
| Item(i, j) | 2 | 1 | 2 | 1 |

- **An early-bound call, and a library function, read what calls nothing last:** a variable, a typed array's element, a Type's field and an
  expression made of them.
- **A late-bound call, a ParamArray, `Array` and `Choose` read a variable last, and an expression in its turn.** They're given the variable
  itself.
- **An array's indexes and `&` are read in turn.**
- **What calls nothing:** brackets, the operators, `Like` among them, and `CInt`, `CByte`, `CBool`, `CLng`, `CSng`, `CDbl`, `CCur`, `CDate`, `CVar`, `CStr`,
  `Abs`, `Int` and `Fix`. Other functions count as calls: `CDec(x)`, `Sqr(x)`, `Val(x)`, `Round(x)`, `Hex$(x)`, `Str$(x)`, `Format$(x)`, `Trim$(x)`, `Asc(x)` and
  `Year(x)` are all read in their turn. `Len`, `Sgn` and `IsNull` were tried too, but give the same answer for 1 and 2, so they show nothing.
- **An index is read with its element.** `P a(l), Bump(l)`, with `P` early-bound, is given the element at the `l` that `Bump` left, through a `ByRef` or
  a `ByVal` parameter. Late-bound, or in `Array`, it's the element at the old `l`.
- **An error comes late too.** `P 1 / z, SetTo(z, 4)` with `z` 0 raises nothing and passes 0.25, and `P a(9), SetTo(l, 7)` raises 9 with `l` already 7.
  Late-bound, or with an element of a Variant's array, the 9 comes first and `l` is left alone.
- **In a class's own code** its fields are variables like any other, and `Me.Field` is a call.
- One odd row: with an element of a Variant's array, `va(1) + 1` is read last, but `(va(1))`, `Abs(va(1))` and `va(1) & ""` aren't.
- **An element of a Variant's array keeps its turn in an early-bound call** with a `ByVal` parameter. `CallByName` passed a meaningless number
  for one, a different one in each build. That's VB6's own fault, and nothing to copy.

### With Doubles, the leftmost part is evaluated last (2026-12-24, #8271, `/make`, p-code, SP6)

**The question.** Every function above returns a Long. What if they return something else?

**The probe.** `f(k)` logs k and returns 1, declared as each type in turn. The log is the order.

| Expression | Long | Single, Double, Date | Currency | Variant |
|---|---|---|---|---|
| `f(1) - f(2)` | 12 | **21** | 12 (native: 21) | 12 |
| `f(1) / f(2)` | **21** | **21** | **21** | 12 |
| `f(1) < f(2)` | 12 | **21** | 12 | 12 |
| `f(1) - f(2) * f(3)` | 123 | **231** | 123 (native: 321) | 123 |
| `f(1) * f(2) / f(3)` | **312** | **231** | **312** (native: 321) | 123 |
| `f(1) < f(2) And f(3) < f(4)` | 1234 | **2413** | 1234 | 1234 |

So with `Pop` a Double, `Pop() - Pop()` on a stack holding 5 and then 3 is 5 - 3, and with `Pop` a Long it's 3 - 5.

**A rule that fits, for p-code:**

- An operator works in floating point when its result is a Single, a Double or a Date: `/` and `^` always; `+`, `-` and `*` when either
  side is one, or for a String in anything but String + String; and a comparison made in Double. With Currency, `+` and `-` don't, unless the
  other side is a Date.
- In a run of such operators, brackets included, the calls in every part but the leftmost go first, in the order written. Then the rest is
  evaluated, the leftmost part with it.
- A Variant on either side makes it an ordinary operator, left to right, as `\`, `Mod`, `&`, `And` and the rest always are.
- A comparison with a Currency on the right, and a Byte or Integer call times a Currency, run their two sides the other way round. A String
  compared with a Boolean, a comparison's result or a Currency runs left to right.
- `Abs`, `Int`, `Fix`, `CDbl` and `CSng` belong to the expression around them, and the calls inside are taken out one by one. `Sqr`, `Sin`, `Cos`,
  `Tan`, `Atn`, `Exp`, `Log`, `Rnd` and `Val` are taken out whole.

**How far it's been tested.** Written from 764 measured expressions, it fits 763. On 1,500 random ones it hadn't seen it gave VB6's order for
1,425; corrected from those and then left alone, 1,337 of another 1,349. Left to right gives 413 of the 1,349. No rule covers the
12 misses, 11 of which have a Currency in them, nor `h.Fld(f(1)) - h.Fld(f(2))`, a property with an argument, which is 12. The random sets show
the order of the calls, not when a variable is read.

### A variable to the left of a call that changes it (2026-12-24, #8271, `/make`, p-code, SP6)

**The probe.** `x op f()`, where `f` changes `x` from 1 to 4 and returns 2, for 24 ways of declaring and writing `x`, nine types of `f` and these
operators: `+ - * / ^ \ Mod & < >= Or`. The table gives the operators for which **`x` is read after `f` has run**; for the others it's read first.

| `x` is | `f` a Byte, Integer, Long | Single, Double | Currency | Date | String | Variant |
|---|---|---|---|---|---|---|
| a Byte or an Integer | `/`, `^` | `+ - * / ^`, `<`, `>=` | `*`, `/`, `^`, `<`, `>=` | `+ - * / ^`, `<`, `>=` | `+ - * / ^`, `<`, `>=` | none |
| a Long | `/`, `^` | `+ - * / ^`, `<`, `>=` | `/`, `^`, `<`, `>=` | `+ - * / ^`, `<`, `>=` | `+ - * / ^`, `<`, `>=` | none |
| a Single or a Double | `+ - * / ^`, `<`, `>=` | `+ - * / ^`, `<`, `>=` | `*`, `/`, `^`, `<`, `>=` | `+ - * / ^`, `<`, `>=` | `+ - * / ^`, `<`, `>=` | none |
| a Currency | `/`, `^` | `*`, `/`, `^` | `/`, `^` | `+ - * / ^`, `<`, `>=` | `*`, `/`, `^` | none |
| a Date | `+ - * / ^`, `<`, `>=` | `+ - * / ^`, `<`, `>=` | `+ - * / ^`, `<`, `>=` | `+ - * / ^`, `<`, `>=` | `+ - * / ^`, `<`, `>=` | none |
| a String | `+ - * / ^`, `<`, `>=` | `+ - * / ^`, `<`, `>=` | `*`, `/`, `^` | `+ - * / ^`, `<`, `>=` | `-`, `*`, `/`, `^`, `<`, `>=` | `<`, `>=` |
| a Variant | all | all | all | `+ - * / ^`, `\`, `Mod`, `<`, `>=`, `Or` | all | all |
| an element of a Variant's array, an object's Variant, a late-bound member | none | none | none | none | none | none |

- **A Variant variable is read after the call, whatever the operator.** So is a Variant field of a Type, and an element of an array of Variants.
- For the rest it's the rule above: the operators that work in floating point read `x` last.
- `s & f()`, with `s` a String variable that `f` changes, gave "22": neither the old value nor the new one. It looks like a read of text
  that `f` had already freed, though that's a guess, and it's nothing to copy.
- With a Date, `&` couldn't be told from the result, so its cells say nothing about `&`.

### Where the expression stands decides too (2026-12-24, #8271, `/make`, p-code, SP6)

**The question.** `f(1) - f(2)`, two Doubles, runs its right-hand side first when it's assigned. Does it everywhere?

**The probe.** 192 statements. `fD` and `fL` return a Double and a Long, `gA` and `gB` take no argument and log a letter, `d1` is a Double, `h` and `o` are
one object, early- and late-bound. `One` and `Two` take `ByVal` Variants, `TwoR` `ByRef` Doubles, `Opt` a `ByVal` Double and an Optional one, `PA` a ParamArray.

**The right-hand side first:**

| Statement | Order |
|---|---|
| `x = gA - gB` | ba |
| `If gA < gB Then x = 1` | ba |
| `Do While gA > gB: Loop` | ba |
| `Select Case gA - gB: Case fD(3): End Select` | ba3 |
| `d(1) = fD(1) - fD(2)` | 21 |
| `h.Fld2 = fD(1) - fD(2)` | 21 |
| `x = Ret()` | 21 |
| `One fD(1) - fD(2)` | 21 |
| `Two 7, fD(1) - fD(2)` | 21 |
| `Call h.Two(7, fD(1) - fD(2))` | 21 |
| `Call o.Two(fD(1) - fD(2), 7)` | 21 |
| `PA fD(1) - fD(2), 7` | 21 |
| `x = Array(fD(1) - fD(2), 7)(0)` | 21 |
| `x = Str$(fD(1) - fD(2))` | 21 |
| `x = (fD(1) - fD(2)) * 2` | 21 |
| `x = "x" & (fD(1) - fD(2))` | 21 |
| `x = -(fD(1) - fD(2))` | 21 |

**Left to right:**

| Statement | Order |
|---|---|
| `Two fD(1) - fD(2), 7` | 12 |
| `TwoR 7, fD(1) - fD(2)` | 12 |
| `Opt fD(1) - fD(2)` | 12 |
| `Call h.Two(fD(1) - fD(2), 7)` | 12 |
| `x = Format$(fD(1) - fD(2), "0")` | 12 |
| `x = Round(fD(1) - fD(2), 1)` | 12 |
| `x = IIf(fD(1) < fD(2), 1, 0)` | 12 |
| `c.Add fD(1) - fD(2)` | 12 |
| `Print #1, fD(1) - fD(2)` | 12 |
| `If 0 > fD(1) - fD(2) Then x = 1` | 12 |
| `x = 2 + (fD(1) - fD(2))` | 12 |
| `x = 2 * (fD(1) - fD(2)) + d1` | 12 |
| `x = d1 - (fL(1) / fL(2))` | 12 |

- **What matters is what's leftmost in the whole expression.** In `2 * (f(1) - f(2))` that's the 2, so both calls are "every other part", and go in
  the order written.
- **In a call, it's the last argument that keeps its leftmost part for the end.** An argument with another after it goes left to right, and one
  the caller left out counts, as in `Opt fD(1) - fD(2)`. So does an argument for a `ByRef` parameter. Late-bound, or for a ParamArray or
  `Array`, each argument is on its own.
- **So `Push Pop() - Pop()` depends on how `Push` declares its parameter:** `ByVal`, it runs right to left, and `ByRef`, which is the default, left to right.
- `fD(fL(1)) - fD(fL(2))` is 2211: a call takes its own arguments with it. For an object's method, `h.D(fL(1)) - h.D(fL(2))`, it's 1221.
- **An error on the left comes after the right has run:** `d(9) - fD(1)`, past the array's end, logs 1 and then raises 9.
