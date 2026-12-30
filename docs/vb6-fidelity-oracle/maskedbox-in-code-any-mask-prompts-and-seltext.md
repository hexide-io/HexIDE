## MaskEdBox in code: any mask, a second mask, texts, prompts and `SelText` (2026-12-28, #1098, `/make`, native and p-code, SP6)

**The question.** What the page on [the mask, its text and keystrokes](the-maskededbox-mask-text-and-keystrokes.md) left open: masks with other characters, clearing and replacing a mask, a new `PromptChar`, signs in a `9` place, letters outside ASCII, and `SelText` over a mask.

**The probe.** 769 rows, each on a form of its own, with the `Change` and `ValidationError` events written down. **The native build gave the same in every row.** No row raised `ValidationError`.

### The rules that the tables show

- **Every character that isn't one of `# 9 ? & C A a > < \` stands for itself in a mask,** letters and `é` too. A `\` at the end is dropped. A mask of only `>`, `<` or `\` has no places, and the box stays free. 64 characters is the longest: with 65 it's error 380.
- **`Mask = ""` takes the mask away and leaves the text as it is,** prompts too: `12__` stays `12__`. `MaxLength` is 64 then.
- **A new mask keeps the text only if the text fits it exactly,** in length and in every place: `12__` from `####` is kept by `&&&&`. Else the box is empty. `>` and `<` change the text that's kept.
- **`Change` comes once for a new mask,** and twice if the mask is shorter than the text: first with the old text, then with the new.
- **`Text =` with a mask wants the whole text, prompts and literals in their places.** Anything else is 380 and leaves the text as it was, and `Change` runs. (Corrected 2026-12-30: this said that it empties the box, which each row's box had been before. See [the other members](maskedbox-autotab-format-and-leaving-it.md).) A text longer than the mask also leaves its own length in `MaxLength`.
- **A `9` takes digits, spaces, `+` and `-`,** a `#` only digits, an `&` and a `C` anything, an `a` letters, digits and spaces, an `A` letters and digits, a `?` letters. Letters like `é` count as letters.
- **`PromptChar =` puts the new prompt in the empty places.** Any one character will do, a digit or a literal's too: with `"1"`, `11-31` has the one digit `3`, and a real `1` typed by code counts as empty. None or two characters are 380.
- **With `PromptInclude` False** `Text` reads without prompts and literals, and takes `1234`, `12`, `""` and `12-34` alike.
- **`FormattedText`** is the text put through `Format`, with spaces for prompts. The text itself stays.
- **`SelText =`** takes the selection out, puts in every character that fits, and lets the rest move up: digits after it aren't lost until there's no more room. What doesn't fit is dropped without an error, literals are skipped, and the caret and the selection's length stay. That's for a box without the focus, as here; in one with the focus both are 0 afterwards ([measured](maskedbox-autotab-format-and-leaving-it.md)).
- **One case is otherwise: a selection that starts on a literal.** Then everything up to the same literal in the new text is dropped, and what stood behind it too: `9` in place of the `-` gives `12-__`, `7-8` gives `12-83`.
- **`ClipMode` 1 reads `SelText` without literals.** One reading I have no rule for: the first two places of `12-34`, selected, read `1234`.
- **`ClipMode`, `BorderStyle` and `Appearance`** take 0 and 1, else 380. `SelStart` and `SelLength` take 99 as the end of the text, and 70000 and -1 are 380. `MaxLength` takes 1 to 64 here, and 0, -1 and 99 are 380.

### `Mask =`, on an empty box and where `Text` was `abc`

| Mask | `Text` | `FormattedText` | `MaxLength` | with `abc` before |
|---|---|---|---|---|
| nothing | empty | empty | 64 | `abc` |
| `\` | empty | empty | 64 | `abc` |
| `##\` | `__` | `  ` | 2 | `__` |
| `#\#` | `_#` | ` #` | 2 | `_#` |
| `?` | `_` | ` ` | 1 | `_` |
| `&` | `_` | ` ` | 1 | `_` |
| `C` | `_` | ` ` | 1 | `_` |
| `a` | `_` | ` ` | 1 | `_` |
| `A` | `_` | ` ` | 1 | `_` |
| `9` | `_` | ` ` | 1 | `_` |
| `#` | `_` | ` ` | 1 | `_` |
| `>` | empty | empty | 64 | `abc` |
| `<` | empty | empty | 64 | `abc` |
| `>?` | `_` | ` ` | 1 | `_` |
| `<?` | `_` | ` ` | 1 | `_` |
| `?>?<?` | `___` | `   ` | 3 | `aBc` |
| `##/##/##` | `__/__/__` | `  /  /  ` | 8 | `__/__/__` |
| `(###) ###-####` | `(___) ___-____` | `(   )    -    ` | 14 | `(___) ___-____` |
| `99` | `__` | `  ` | 2 | `__` |
| `&&&` | `___` | `   ` | 3 | `abc` |
| `CCC` | `___` | `   ` | 3 | `abc` |
| `>AAA` | `___` | `   ` | 3 | `ABC` |
| `<AAA` | `___` | `   ` | 3 | `abc` |
| `AaA` | `___` | `   ` | 3 | `abc` |
| 64 times `#` | 64 prompts | 64 spaces | 64 | 64 prompts |
| 65 times `#` | empty | empty | 64, error 380 | `abc` |
| `Tel ##` | `Tel __` | `Tel   ` | 6 | `Tel __` |
| `a-a` | `_-_` | ` - ` | 3 | `_-_` |
| `\A#` | `A_` | `A ` | 2 | `A_` |
| `>#<#` | `__` | `  ` | 2 | `__` |
| `#>` | `_` | ` ` | 1 | `_` |
| `\\#` | `\_` | `\ ` | 2 | `\_` |
| any of `X` `L` `0` `!` `*` `[` `]` `{` `@` `%` `$` `+` `=` `;` `'` `é` `x` `B` `d` `c` `.` `,` `:` `/` `-` `(` `)` a space | itself | itself | 1 | itself |

### `Text =`, by mask

`Text`, or the error; after an error `Text` is what it was before, here the empty mask.

| `Text =` | `##-##` | `99-99` | `&&-&&` | `CC-CC` | `AA-AA` | `aa-aa` | `??-??` |
|---|---|---|---|---|---|---|---|
| nothing | error 380 | error 380 | error 380 | error 380 | error 380 | error 380 | error 380 |
| `1` | error 380 | error 380 | error 380 | error 380 | error 380 | error 380 | error 380 |
| `12` | error 380 | error 380 | error 380 | error 380 | error 380 | error 380 | error 380 |
| `123` | error 380 | error 380 | error 380 | error 380 | error 380 | error 380 | error 380 |
| `1234` | error 380 | error 380 | error 380 | error 380 | error 380 | error 380 | error 380 |
| `12-3` | error 380 | error 380 | error 380 | error 380 | error 380 | error 380 | error 380 |
| `12-34` | `12-34` | `12-34` | `12-34` | `12-34` | `12-34` | `12-34` | error 380 |
| `1_-34` | `1_-34` | `1_-34` | `1_-34` | `1_-34` | `1_-34` | `1_-34` | error 380 |
| `__-__` | `__-__` | `__-__` | `__-__` | `__-__` | `__-__` | `__-__` | `__-__` |
| `ab-cd` | error 380 | error 380 | `ab-cd` | `ab-cd` | `ab-cd` | `ab-cd` | `ab-cd` |
| `1a-34` | error 380 | error 380 | `1a-34` | `1a-34` | `1a-34` | `1a-34` | error 380 |
| `12-345` | error 380 | error 380 | error 380 | error 380 | error 380 | error 380 | error 380 |
| `12/34` | error 380 | error 380 | error 380 | error 380 | error 380 | error 380 | error 380 |
| ` 1-34` | error 380 | ` 1-34` | ` 1-34` | ` 1-34` | error 380 | ` 1-34` | error 380 |
| `1 -34` | error 380 | `1 -34` | `1 -34` | `1 -34` | error 380 | `1 -34` | error 380 |
| `-1-23` | error 380 | `-1-23` | `-1-23` | `-1-23` | error 380 | error 380 | error 380 |
| `+1-23` | error 380 | `+1-23` | `+1-23` | `+1-23` | error 380 | error 380 | error 380 |
| `é1-23` | error 380 | error 380 | `é1-23` | `é1-23` | `é1-23` | `é1-23` | error 380 |
| `12-3_` | `12-3_` | `12-3_` | `12-3_` | `12-3_` | `12-3_` | `12-3_` | error 380 |
| `_2-34` | `_2-34` | `_2-34` | `_2-34` | `_2-34` | `_2-34` | `_2-34` | error 380 |
| `1234_` | error 380 | error 380 | error 380 | error 380 | error 380 | error 380 | error 380 |

| `Text =` | `99` | `##` | `9` | `#` | `&&` | `aa` |
|---|---|---|---|---|---|---|
| `12` | `12` | `12` | error 380 | error 380 | `12` | `12` |
| `+1` | `+1` | error 380 | error 380 | error 380 | `+1` | error 380 |
| `-1` | `-1` | error 380 | error 380 | error 380 | `-1` | error 380 |
| `1-` | `1-` | error 380 | error 380 | error 380 | `1-` | error 380 |
| ` 1` | ` 1` | error 380 | error 380 | error 380 | ` 1` | ` 1` |
| `1 ` | `1 ` | error 380 | error 380 | error 380 | `1 ` | `1 ` |
| `é` | error 380 | error 380 | error 380 | error 380 | error 380 | error 380 |
| `a` | error 380 | error 380 | error 380 | error 380 | error 380 | error 380 |
| `+` | error 380 | error 380 | `+` | error 380 | error 380 | error 380 |
| `-` | error 380 | error 380 | `-` | error 380 | error 380 | error 380 |
| `_` | error 380 | error 380 | `_` | `_` | error 380 | error 380 |
| `1_` | `1_` | `1_` | error 380 | error 380 | `1_` | `1_` |

### `SelText =` with `Mask = "##-##"` and `Text = "12-34"`

| `SelStart`, `SelLength` | `9` | nothing | `78` | `7-8` | `a` | `987654` | `-` | `_` |
|---|---|---|---|---|---|---|---|---|
| 0, 0 | `91-23` | `12-34` | `78-12` | `78-12` | `12-34` | `98-76` | `12-34` | `12-34` |
| 0, 1 | `92-34` | `23-4_` | `78-23` | `78-23` | `23-4_` | `98-76` | `23-4_` | `23-4_` |
| 0, 2 | `93-4_` | `34-__` | `78-34` | `78-34` | `34-__` | `98-76` | `34-__` | `34-__` |
| 0, 5 | `9_-__` | `__-__` | `78-__` | `78-__` | `__-__` | `98-76` | `__-__` | `__-__` |
| 1, 0 | `19-23` | `12-34` | `17-82` | `17-82` | `12-34` | `19-87` | `12-34` | `12-34` |
| 1, 2 | `19-34` | `13-4_` | `17-83` | `17-83` | `13-4_` | `19-87` | `13-4_` | `13-4_` |
| 2, 0 | `12-93` | `12-34` | `12-78` | `12-78` | `12-34` | `12-98` | `12-34` | `12-34` |
| 2, 1 | `12-__` | `12-__` | `12-__` | `12-83` | `12-__` | `12-__` | `12-34` | `12-__` |
| 3, 2 | `12-9_` | `12-__` | `12-78` | `12-78` | `12-__` | `12-98` | `12-__` | `12-__` |
| 4, 1 | `12-39` | `12-3_` | `12-37` | `12-37` | `12-3_` | `12-39` | `12-3_` | `12-3_` |
| 5, 0 | `12-34` | `12-34` | `12-34` | `12-34` | `12-34` | `12-34` | `12-34` | `12-34` |
| 9, 9 | `12-34` | `12-34` | `12-34` | `12-34` | `12-34` | `12-34` | `12-34` | `12-34` |
| 0, 9 | `9_-__` | `__-__` | `78-__` | `78-__` | `__-__` | `98-76` | `__-__` | `__-__` |

### What `SelText` reads

The same with `PromptInclude` True and False.

| `SelStart`, `SelLength` | `ClipMode` 0 | `ClipMode` 1 |
|---|---|---|
| 0, 0 | nothing | nothing |
| 0, 1 | `1` | `1` |
| 0, 2 | `12` | `1234` |
| 0, 5 | `12-34` | `1234` |
| 1, 0 | nothing | nothing |
| 1, 2 | `2-` | `2` |
| 2, 0 | nothing | nothing |
| 2, 1 | `-` | nothing |
| 3, 2 | `34` | `34` |
| 4, 1 | `4` | `4` |
| 5, 0 | nothing | nothing |
| 9, 9 | nothing | nothing |
| 0, 9 | `12-34` | `1234` |
