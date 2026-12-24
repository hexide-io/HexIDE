## A variable handed to a default member as its index (2026-12-24, #8357, `/make`, native and p-code, SP6)

**The question.** A class's default member takes its index `ByRef` unless it says `ByVal`. When the call leaves the
member's name out, as `b(v) = 5` does, can the member still write to the caller's `v`?

**The probe.** VB6 SP6, `/make`, native code and p-code. **Both logged the same lines.**

- **`Bag`'s default member is `Item(x As Variant)`:** its Get does `x = x + 1` and returns it, its Let `x = x + 10`, and its Set
  `x = x + 20`. `Num`'s is the same with `n As Long`.
- **`b` is `As New Bag`,** `o` is `As Object`, `bags` an array of `Bag`, `u` a `Type` with a `Bag` in it, and `c` a
  `Collection`. `MakeBag()` returns a new one. `h` is a class with `Property Get Held() As Bag` and `Public Pub As New Bag`,
  and `oh` is the same object `As Object`.
- `v` is a Variant holding 1 before each line, and the table gives what it holds after.

### Yes, however the object is reached

| The object | `r = …(v)` | `…(v) = 5` | `Set …(v) = b` |
|---|---|---|---|
| `b.Item(v)` | 2 | 11 | 21 |
| `b(v)` | 2 | 11 | 21 |
| `o(v)` | 2 | 11 | 21 |
| `MakeBag()(v)` | 2 | 11 | 21 |
| `bags(0)(v)` | 2 | 11 | 21 |
| `u.b(v)` | 2 | 11 | 21 |
| `c(1)(v)` | 2 | 11 | not run |
| `h.Held(v)` | 2 | won't compile | 21 |
| `h.Pub(v)` | 2 | won't compile | not run |
| `oh.Held(v)` | 2 | 11 | not run |
| `oh.Pub(v)` | 2 | 11 | not run |

**The obvious guess was that a call's result, `MakeBag()(v)`, would get a copy,** since nothing names the member. It
doesn't: every form that compiles writes `v`.

**`h.Held(v) = 5` and `h.Pub(v) = 5` don't compile,** with "Wrong number of arguments or invalid property assignment". The
same two compile as a read, as a `Set`, and through `oh`.

### Which variables

| Index | Read | Assigned to |
|---|---|---|
| `i As Integer`, holding 1: `b(i)`, `MakeBag()(i)`, `o(i)` | 2 | 11 |
| an array's element, `b(a(1))` and `MakeBag()(a(1))` | 2 | 11 |
| a `Type`'s field, `b(u.n)` | 2 | 11 |
| `g As Long` to `Num`: `m(g)`, `MakeNum()(g)`, `om(g)` | 2 | 11 |
| in parentheses, `b((v))` and `MakeBag()((v))` | 1 | 1 |

- **`h.Give(v)(v)`,** where `Give(k As Variant)` adds 100 to `k` and returns the `Bag`, leaves `v` at 102, and `h.Give(v)(v) = 5`
  at 111.
- **The assigned value is read before the index is written:** `b(v) = v` hands the Let 1, and `b(v) = v + 1` hands it 2.
  `b(v) = b(v)` hands it 2, and `v` ends at 12.
- **Late-bound, a variable of another type is error 13** for a `ByRef n As Long`: `om(i)` with an Integer, and `om(v)` with a
  Variant holding one, read or assigned to. The variable keeps its 1.

### One variable given for both indexes

`Two`'s default member is `Item(Optional x As Variant = 5, Optional y As Variant = 6)`, which sets `x = 3` and then asks
`IsMissing(y)`. `v` is an `Optional` Variant that the caller left out.

`t.Item(v, v)`, `t(v, v)`, `ot(v, v)` and `MakeTwo()(v, v)`, read or assigned to, all say **False**, and `IsMissing(v)` is False
afterwards. `x` and `y` are both `v`, so writing one supplies the other.

### Not measured

- A default Sub or Function, and a `ByVal` index, which has nothing to write.
- A form's or a UserControl's own default member.
- What a late-bound call does with a String or an object for `n As Long`.
