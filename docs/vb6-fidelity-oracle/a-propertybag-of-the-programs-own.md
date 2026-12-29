## A PropertyBag of the program's own: names, values and defaults (2026-12-28, #4741, `/make`, native and p-code, SP6)

**The question.** What do `WriteProperty` and `ReadProperty` take as a name and as a value, and when is a value left out because it equals its default?

**The probe.** `Dim p As New PropertyBag`, 32 rows with odd names, 25 kinds of value alone, and each of the 25 with each of the 25 as its default, 625 rows. A row says whether `ReadProperty("a", "none")` finds the value afterwards. **The native build gave the same in every row.**

### Names

- **A number, a Boolean or a Date is taken as its text:** `p.WriteProperty 5, 7` is read back with `5`.
- **An empty name is error 5,** for writing and reading, and so is `Empty`. Null is 94, `CVErr` and an array 13.
- **Names don't depend on case.** `ReadProperty("A")` finds `a`.
- **The same name written twice is there twice, and `ReadProperty` gives the first.** With `a` and then `A` in the bag, `ReadProperty("a")` gives the first and `ReadProperty("A")` the second.

### Values

- **Every type of number, a Date, a Boolean, a String, Null, Empty, a `CVErr`, a Byte array, Nothing, a picture and a font** come back as they were, with their type.
- **Any other array is error 328,** `Illegal parameter.  Can't write arrays`. That's so for `Array(1, 2)` and an array of Longs.
- **A Collection, or an object of a class that doesn't persist, is error 330,** `Illegal parameter.  Can't write object because it does not support persistence.`
- **A name that isn't there** is error 327 without a default, `Data value named 'a' not found`.

### When a value is left out

The row is the value, the column the default. *out* is a value that wasn't written, and an empty cell one that was.

| | 5, any number type | `5@` | `CDec(5)` | `CDate(5)` | `True` | `"5"` | `"ab"` | `""` | `Null` | `Empty` | `CVErr(5)` | a Byte array | Nothing | a Collection | a picture | a font |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 5, any number type | *out* | *out* | *out* | *out* |  | *out* |  |  |  |  |  |  |  |  |  |  |
| `CDec(5)` | *out* |  | *out* | *out* |  | *out* |  |  |  |  |  |  |  |  |  |  |
| `CDate(5)` | *out* | *out* | *out* | *out* |  |  |  |  |  |  |  |  |  |  |  |  |
| `True` | *out* | *out* | *out* | *out* | *out* | *out* |  |  |  |  |  |  |  |  |  |  |
| `"5"` | *out* | *out* | *out* |  |  | *out* |  |  |  |  |  |  |  |  |  |  |
| `"ab"` |  |  |  |  |  |  | *out* |  |  |  |  |  |  |  |  |  |
| `"AB"` |  |  |  |  |  |  |  |  |  |  |  |  |  |  |  |  |
| `""` |  |  |  |  |  |  |  | *out* |  | *out* |  |  |  |  |  |  |
| `Null` | *out* | *out* | *out* | *out* | *out* | *out* | *out* | *out* | *out* | *out* |  |  | *out* | *out* | *out* | *out* |
| `Empty` | *out* | *out* | *out* | *out* | *out* | *out* | *out* | *out* |  | *out* |  |  | *out* | *out* | *out* | *out* |
| `CVErr(5)` |  |  |  |  |  |  |  |  |  |  | *out* |  |  |  |  |  |
| a Byte array |  |  |  |  |  |  |  |  |  |  |  |  |  |  |  |  |
| Nothing |  |  |  |  |  |  |  |  |  |  |  |  | *out* |  |  |  |
| a picture |  |  |  |  |  |  |  |  |  |  |  |  |  |  | *out* |  |
| a font |  |  |  |  |  |  |  |  |  |  |  |  |  |  |  | *out* |

- **The rows fit one rule: the default is converted to the type of the value, and then compared.** So `True` is left out where the default is 5, because 5 as a Boolean is `True`, and 5 is written where the default is `True`, because `True` as a number is -1. `"5"` is left out for 5, and `""` for Empty.
- **Two rows don't fit it:** a Date 5 with the default `"5"` is written, and so is `CDec(5)` with the default `5@`.
- **A Null is left out with nearly every default,** Empty, texts, numbers, Nothing and objects among them. It's written if the default is a `CVErr` or an array. **Empty is the same, but written if the default is Null.** So a program that keeps Null in its bag with a default gets the default back.
- **Texts are compared by case,** `"ab"` with the default `"AB"` is written.
- **A Byte array is always written,** the same one as its default too. An object is left out only if it's the same object.

### `Contents`

- An empty bag gives a Byte array without elements. With `a` = 1 in it, it has 24 bytes.
- `p.Contents =` a number, a text, Null or Empty is 13, and a text that `Contents` was put in is 13 too. Bytes that aren't a bag, or a bag cut short, are 5. In a second bag, `q.Contents = p.Contents` brings everything.
- Late-bound, `o.Contents(1)` is 451, and `ReadProperty` without a name or `WriteProperty` without a value 450. `r = p` is 438.
