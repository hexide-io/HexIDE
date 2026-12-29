## `LoadResString`, `LoadResData` and `LoadResPicture` with odd names, types and languages (2026-12-28, #2626, `/make`, native and p-code, SP6)

**The question.** What do they take as an identifier and a type, and which of several languages do they choose?

**The probe.** A `.res` with a string table, data of type 10, a type `CUSTOM` and a bitmap, and fifteen pieces of data in one to three languages each. 340 rows, the languages under six regional settings of the user: British, US, Australian, German, Austrian and French. **The native build gave the same in every row.**

| Identifier | `LoadResString` | `LoadResData(…, 10)`, `LoadResPicture(…, 0)` |
|---|---|---|
| 101, 101.4 | the text | the data |
| `"101"` | the text | **326, `Resource with identifier '101' not found`:** a text is a name |
| `"#101"` | 13 | the data |
| `"x"`, `""` | 13 | 326 |
| 100, 0, Empty | 326 | 326 |
| -1, True | 326 for `65535` | the same |
| 70000 | 5 | 5 |
| 1E+10 | 6 | 326 for `10000000000` |
| Null | 94 | 13 |
| `CVErr(5)`, an array | 13 | 13 |

| Type | `LoadResData(101, …)` |
|---|---|
| 10, `"#10"` | the bytes |
| `"CUSTOM"`, `"custom"` | the bytes. Names of data don't depend on case either |
| 6 | **the String 101 itself, not bytes** |
| 2, 2.5 | the bitmap's bytes, without a file header |
| `"10"`, `"NOPE"`, 0, -1, 3, 14, 99, Empty | 326 |
| 70000 | 5 |
| Null, `CVErr(5)` | 13 |

| Kind | `LoadResPicture(101, …)` |
|---|---|
| 0, `"0"`, 0.4, Empty | the bitmap |
| 1, 2 | 326, there's no icon or cursor of that number |
| 3, -1 | 485, `Invalid picture type` |
| `"x"`, Null | 13, 94 |

Too few arguments are "Argument not optional", and one too many is "Wrong number of arguments or invalid property assignment", both when compiling.

### More numbers and names

| The number | |
|---|---|
| 0 to 65535 | itself |
| -1 to -32768 | plus 65536: -1 and True are 65535, -2 is 65534. The message names that number, `Resource with identifier '65535' not found` |
| anything else, 65536, 70000, -32769 | error 5 |
| 1E+10, more than a Long holds | `LoadResString`: error 6. The other two: 326 for `'10000000000'` |

Every number is rounded as a Long is: 100.5 is 100, 101.5 is 102. Byte, Boolean, Currency, Date and Decimal are taken too.

**A name that begins with `#`** is a number: blanks after the `#` don't count, then come the digits, and what follows them doesn't count. `"#0101"`, `"# 101"` and `"#101x"` are 101, `"#10"` is the type 10. Without a digit, or beyond 65535, it's error 326 with the text as written: `'#'`, `'#-1'`, `'#&H65'`, `'#70000'`, `'# 65637'`.

**`LoadResData(…, 6)` gives the String:**

| Call | VB6 |
|---|---|
| `LoadResData(101, 6)`, `(101.4, 6)`, `(101, 6.4)`, `(101, 5.5)` | the String 101 |
| `(999, 6)`, `(7, 6)`, an empty string, `(Empty, 6)` | 326 for that number |
| `(-1, 6)` | 326 for `'65535'` |
| `(70000, 6)`, and any text: `("101", 6)`, `("#101", 6)`, `("x", 6)` | **error 5** |
| `(Null, 6)` | 13 |
| the type `"#6"` or `"6"` | 326 for the identifier |

An error 326 from `LoadResData` names the identifier, never the type.

### Which language

**One order for all types:** the user's own language and country; that language with no country; neutral; **the language the program's interface is in, which is Windows' own language if the program hasn't chosen one** (US English in the table here); and in the end the lowest language number that's there. Another country's form of the user's language isn't preferred, and the order in the `.res` doesn't count. The user's language is the regional setting, `GetUserDefaultLCID`.

| The resource is there in | user's region British | US | Australian | German | Austrian | French |
|---|---|---|---|---|---|---|
| German, French | German | German | German | German | German | **French** |
| German, French, Spanish | German | German | German | German | German | **French** |
| US English, German | US | US | US | **German** | US | US |
| neutral, German | neutral | neutral | neutral | **German** | neutral | neutral |
| US English, neutral | neutral | **US** | neutral | neutral | neutral | neutral |
| British and US English | **British** | US | US | US | US | US |
| Australian and US English | US | US | **Australian** | US | US | US |
| neutral English, US English | **neutral English** | US | **neutral English** | US | US | US |
| neutral German, US English | US | US | US | **neutral German** | **neutral German** | US |
| Austrian, neutral German, US English | US | US | US | **neutral German** | **Austrian** | US |
| German, Austrian | German | German | German | German | **Austrian** | German |
| Austrian, French | French | French | French | French | **Austrian** | French |
| Canadian English, German | German | German | German | German | German | German |
| Australian, Canadian English | Australian | Australian | Australian | Australian | Australian | Australian |
| French, US English | US | US | US | US | US | **French** |
| US English, British, German, neutral | **British** | **US** | neutral | **German** | neutral | neutral |

The numbers: neutral 0, neutral German 0x0007, neutral English 0x0009, German 0x0407, US 0x0409, French 0x040C, British 0x0809, Austrian 0x0C07, Australian 0x0C09, Spanish 0x0C0A, Canadian 0x1009.

The Windows itself was in US English throughout this table. The next section takes that apart.

### The fourth step is the interface language, not US English

**The probe.** 39 resources in two to four languages each, as data, bitmap, string and picture. The program set its own interface language before the first `LoadRes…`, with `SetThreadPreferredUILanguages` or `SetProcessPreferredUILanguages` and `MUI_LANGUAGE_NAME`, and wrote down what the call gave and the list of languages after it. Windows in US English, the region Austrian and British, and once more with the system locale German after a restart. Beside each answer stood what `FindResource` finds in the same program. **The order below gives all 2,340 answers of VB6,** 1,170 a build, native and p-code alike, and the 2,340 of `FindResource` without its first step. The four kinds never differed.

1. The region, `GetUserDefaultLCID`: with its country, then the language with no country. This is VB6's own step, `FindResource` doesn't have it. The rest is as `FindResource` does it.
2. Neutral.
3. **The program's interface languages one after the other, each with its country and then with no country.** The list as `GetThreadPreferredUILanguages` gives it: first what the thread or the process has chosen, both alike, then the user's, then Windows' own.
4. The thread's locale, `SetThreadLocale`. British was found after it too, whatever had been set. `GetThreadLocale` said 0x0809 at the start of every run, with either region, either system locale and after the restart, while `GetUserDefaultLCID` followed the region. What sets it wasn't found; the programs were started from a remote session.
5. **The system locale,** the one for programs without Unicode.
6. The lowest language number.

| The resource is there in | nothing set | interface German (Germany) | interface German (Austria) | system locale German (Germany) |
|---|---|---|---|---|
| US English, German | US | **German** | US | US |
| neutral, German | neutral | neutral | neutral | neutral |
| neutral, US English, German | neutral | neutral | neutral | neutral |
| US English, German, French | US | **German** | US | US |
| US English, Swiss German | US | US | US | US |
| US English, neutral German (region British) | US | **neutral German** | **neutral German** | US |
| US English, Austrian (region British) | US | US | **Austrian** | US |
| Canadian English, German | German | German | German | German |
| Arabic, German | Arabic | **German** | Arabic | **German** |
| Arabic, German, French | Arabic | **German** | Arabic | **German** |

The region was Austrian unless it says otherwise. With a British one the first five, Canadian English with German, and the last two gave the same.

- **Another country's form of the interface language isn't taken:** with German (Austria) set, a German (Germany) text isn't found by this step.
- **Neutral comes before the interface language,** the region before both.
- **The system locale comes after the interface languages,** and so after US English here.

(scope: reasoned, not checked: that a German Windows gives a program that sets nothing the same list, and that on an ordinary desktop the 0x0809 of step 4 would be the region. Not separated: where that 0x0809 stands against the thread's own locale and the system locale, and the user's interface language against Windows' own, which were both US English. And whether US English is a step of its own can't be seen on a Windows in US English: it was in the list every time. Neither can the system locale's and the thread's language with no country, for no resource here told them from the lowest number.)
