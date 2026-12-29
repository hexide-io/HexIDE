## App's OLE and unattended members: what each reads and what it takes (2026-12-28, #8842, `/make`, native and p-code, SP6)

**The question.** Ten members of `App` besides `hInstance` and `ThreadID` are read by programs now and then. What does each read in a plain Standard EXE, which can be set, and what happens with a value that doesn't fit?

**The probe.** Each member read, read late (`As Object`), and set to 18 values from a Variant, to 5, to a text of 300 characters, late, through `CallByName` and in a `With`. The members are put back before each row. 351 rows, and 24 more for the titles and the errors' texts. Native and p-code gave the same. Not asked under F5.

### Seven can be set, three can't

| Member | Type | At the start | Can be set |
|---|---|---|---|
| `OleServerBusyTimeout` | Long | 10000 | yes |
| `OleRequestPendingTimeout` | Long | 5000 | yes |
| `OleServerBusyRaiseError` | Boolean | False | yes |
| `OleServerBusyMsgText`, `OleRequestPendingMsgText` | String | empty | yes |
| `OleServerBusyMsgTitle`, `OleRequestPendingMsgTitle` | String | **what `App.Title` is** | yes |
| `NonModalAllowed` | Boolean | True | no |
| `RetainedProject`, `UnattendedApp` | Boolean | False | no |

**The three that can't be set:** "Can't assign to read-only property" when compiling. Through `As Object` or `CallByName` it's error 383, "'NonModalAllowed' property is read-only", and error 382, "'UnattendedApp' property cannot be set at run time", for the other two. The value stays.

### What they take

| Assigned | The two timeouts | `OleServerBusyRaiseError` | The four texts |
|---|---|---|---|
| 100, 0, 2147483647 | taken | True, False, True | `"100"`, `"0"`, `"2147483647"` |
| **-1, -2147483648, True** | **error 380, "Invalid property value"** | True | `"-1"`, `"-2147483648"`, `"True"` |
| 2.5 and 3.5 | 2 and 4 | True | `"2.5"`, `"3.5"` |
| `"7"` | 7 | True | `"7"` |
| `"x"`, `""` | error 13 | error 13 | taken |
| Empty, False | 0 | False | `""`, `"False"` |
| Null | error 94 | error 94 | error 94 |
| 3000000000 | error 6 | True | `"3000000000"` |
| `#1/2/2003#` | 37623 | True | the date as a text |
| `CVErr(5)`, an array | error 13 | error 13 | error 13 |

- **After an error the old value stays.** With 77 in it, `= -1` leaves 77.
- A text of 300 characters is kept whole.

### The titles follow `App.Title`

| | reads |
|---|---|
| never set, then `App.Title = "Zed"` | `Zed` |
| set to `"mine"`, then `App.Title = "Zed"` | `mine` |
| set to `"mine"`, then to `""` or `vbNullString`, then `App.Title = "Zed"` | `Zed` |
| **`App.Title = "Zed"`, set to `"Zed"`, then `App.Title = "Two"`** | **`Two`** |
| never set, `App.Title = ""` | empty |

It's the title and not the project's or the exe's name: with `App.Title = "Zed"` those two still read `P`. In the fourth row a text equal to the title counts as none.
