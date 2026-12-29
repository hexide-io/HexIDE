## `Select Case` at its edges: errors in a Case, Bytes beside True, arrays, big numbers (2026-12-25, `/make`, native and p-code, SP6)

**The probe.** About 800 blocks, asked for by whoever was writing the fixes for #8453 and #8795. Run on the Win10 guest on 2026-12-25 (hexide-vb6). p-code is what's given; native code differs only where it says so.

**An error in a Case's own test runs that Case's body,** under `On Error Resume Next`, and the blocks behind it are done: for a value, `Is >`, both ends of `To`, and any place in a list. A Function that raises, a division by zero, `CLng("x")` and Nothing's member all do it. An entry behind one that has matched isn't worked out as p-code; native works it out, and `Err.Number` is set then.

**An array beside a Case is error 13 on either side,** `Case Null` and `Case Empty` included, and that Case's body runs. A typed number beside `Case Null` is 94. `Select Case Null` matches nothing, not even `Case Null`, without an error. `Select Case Empty` matches `Case Empty`.

**An element read through a call is a Variant:** `G()(0)` with `G() As String()` or `As Long()`, like `Split(t)(0)`. The same element of a declared array, `a(0)`, is typed.

**Byte and True,** `b` from 0 to 255. The cells say for which `b` the Case matches:

| Selector | `Case b` | `b To b` | `True To True` | `b To 255` | `True To b` | `b To True` | `Is < b` | `Is > b` |
|---|---|---|---|---|---|---|---|---|
| `True` | 1–255 | 1–255 | all | 1–255 | all | 1–255 | 0 | none |
| `b` | all | all | none | all | all | all (native: none) | none | none |
| `i`, an Integer with `b`'s value | all | all | none | all | all | none | none | none |
| a Variant holding True | **255** | **255** | all | all | 255 | all | none | 0–254 |

So a typed True takes the Byte as a Boolean, where every value but 0 is True. A True in a Variant is the Byte 255.

**A Single against a big number is compared as a Double, and nothing overflows:** `Is < 1E+308` matches 1.5, `0 To 1E+308` too, and `Case 1E+39` doesn't. **A text is different: `Case "1E+308"` and `Is < "1E+308"` raise 6** for a variable `As Single`, since the text is turned into a Single. For a Single in a Variant they compare as text. With a Variant holding 1E+308, native raises 6 and p-code doesn't.

**A Date and a Variant's text:** a variable `As Date` turns the text into a Date, so `"1.5"`, `"12:30"`, `"1/2/2000"` and `"36527.5"` compare by value, and `"abc"` and `""` raise 13. **A Date in a Variant never equals a text, and is less than any text,** its own included.

**`LenB(z)` with `z As String * n` is an Integer up to n = 16383,** where it's 32766, and a Long from 16384. `Len(z)` is always a Long. That matters in `LenB(z) * 100`, which overflows up to 16383.
