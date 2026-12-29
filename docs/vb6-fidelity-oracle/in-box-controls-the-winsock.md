## In-box controls: the Winsock (2026-12-26, #6394, `/make`, native and p-code, SP6)

**The question.** What does a program see of a Winsock (`MSWinsockLib.Winsock`): when do its events come, what do they say, what goes over the line, and which
mistakes are an error in the code and which an `Error` event?

**The probe.** VB6 SP6 (6.00.9782) with MSWINSCK.OCX 6.01.9782, on Windows 10.
- **The other side** was a small .NET server on 127.0.0.1, with one behaviour for each port: echo, keep, send in pieces, send and close, reset. It logged every byte it got.
- **The client** ran 23 parts from its `Form_Load`, which waited with `DoEvents` and logged each event, each change of `State` and each error, with the time.
- **How much it takes in, a slow other side, and a pause** were three more programs, on 2026-12-27. The first was native only, the other two ran in the IDE.
- **What `GetData` and `SendData` take, and how an address may be written,** was a program of twelve parts, on 2026-12-27, native only.
- **Boxes, clicks during a download, and a second listener** were nine small programs on 2026-12-28, native and p-code. Each was its own other side.
- **The server and UDP** were a second program with two clients, a listener and a control array.
- **Native and p-code gave the same answers.** Only two things change from run to run: the number that a failed read leaves in a `Long`, and whether a million bytes go out in one step or two. The machine has no network, so everything here is between programs on one computer.

**The answer in short: a Winsock only does something while the program is idle, in `DoEvents`, or showing a box or a dialog.** What the program sends goes out then, and what
arrives is reported then. A `Close` right after a `SendData` therefore sends nothing.

### Connecting

| Program | VB6 |
|---|---|
| `Connect` to an address | returns at once, with `State` 6 |
| ... then in `DoEvents` | the `Connect` event, with `State` 7 |
| `Connect` to a name | `State` 4, then 6, then the event with 7 |
| 1.5 seconds of work after `Connect`, without `DoEvents` | `State` stays 6 and `BytesReceived` 0, though the other side has long accepted and sent something. At the next `DoEvents`: `Connect`, `DataArrival` with all of it, `Close` |
| In the `Connect` event | `RemoteHostIP` is the address, `LocalPort` the port Windows chose, and `SocketHandle` a number |
| `Connect "127.0.0.1", "7001"`, `Connect "127.0.0.1"`, `Connect , 7001` | each works. What's left out is `RemoteHost` or `RemotePort`, and what's given is kept there |
| `RemoteHost = ""`, then `Connect` | `State` 4, and connects to this computer |
| `"127.1"`, `"127.0.0.1 "` with a space after it | `State` 6: addresses |
| `" 127.0.0.1"` with a space before it, `"http://127.0.0.1"`, `"::1"` | `State` 4, then `Error` 11001: names that nobody has |
| `RemoteHost = 5`, `RemotePort = "81"`, `RemotePort = 1.5` | "5", 81 and 2 |
| `Close` right after `Connect`, also while the name is looked up | `State` 0, and no event |
| `Close` and `Connect` in the `Close` event | connects again |
| After `Close` | `RemoteHost`, `RemotePort` and `RemoteHostIP` are kept, `LocalPort` is what the program set, and `SocketHandle` is -1 |

### What arrives

| Other side, or program | VB6 |
|---|---|
| "AAA", "BBBB" and "CCCCC", 250 ms apart, and the program fetches nothing | `DataArrival` 3, 7 and 12: `bytesTotal` is all that's waiting |
| ... and `GetData` later | all twelve in one text. Nothing more happens |
| ... with `GetData s, vbString, 2` in the handler | `DataArrival` 3, 5 and 8. What's left doesn't raise the event again by itself |
| ... with `DoEvents` in the handler, before `GetData` | `DataArrival` comes again inside itself, three deep. The innermost gets all twelve, the outer two an empty text and no error |
| 100,000 bytes at once, fetched in the handler | `DataArrival` 65536, then 34464 |
| ... not fetched | 65536, then 100000. `GetData` gives all of it |
| 64 MB, as fast as the other side can, and the program calls `DoEvents` and fetches nothing | all of it is taken in, with 1,367 `DataArrival`. No limit up to there, and more wasn't sent |
| ... while the program works for 3 seconds without `DoEvents` | the other side has to wait after about 16 MB. No event is raised until `DoEvents` |
| "AAA" was reported, nine more bytes have arrived, and the program hasn't called `DoEvents` since | `BytesReceived` 3, and `GetData` gives "AAA". Then `BytesReceived` is 0. **Only what an event has brought in counts.** The next `DoEvents` raises `DataArrival` 9 |
| While a `MsgBox` is up | `DataArrival` comes, and its handler runs |
| Data without a pause for six seconds, and 50 ms of work in each `DataArrival`, without `DoEvents` | **a click with the mouse waits until all of it is through:** four clicks, and their four `Click` events right after the last `DataArrival`. A `Timer` of 100 ms doesn't tick until then, and the ticks it missed don't come later |
| ... and another program posts the click to the button | `Click` comes between two `DataArrival` |
| `PeekData` | as `GetData`, and everything stays |
| `GetData` with nothing there | an empty text, no error |
| `Close` in `DataArrival`, with more on its way | `State` 0, and no event after it |
| `Close` in the form's `DataArrival`, and a class has the same Winsock in a `WithEvents` variable | the class's `DataArrival` still comes, after the form's, with the same `bytesTotal`. `State` is 0 there, and `GetData` is error 40006 |

**`GetData` by the variable's type,** with the bytes 1 to 12 waiting:

| Call | Gets | Left |
|---|---|---|
| `GetData b`, a `Byte` array | all, from 0 to 11 | 0 |
| `GetData v`, an empty Variant | a `Byte` array | 0 |
| `GetData v, vbString` | a String | 0 |
| `GetData v`, a Variant that holds a String or a Long | the same type again | 0, 8 |
| `GetData i`, `n`, `d`, `y`, `f`: an Integer, a Long, a Double, a Byte, a Boolean | 513, 67305985, the double of eight bytes, 1, True | 10, 8, 4, 11, 10 |
| `GetData v, vbInteger` | an Integer | 10 |
| `GetData v, vbLong, 2` | no error, though a Long needs four bytes. `v` is a Long with an accidental number | 12 |
| `GetData s, , 5` and `GetData b, vbArray + vbByte, 4` | five characters, four bytes | 7, 8 |
| `GetData s, vbString, 0` | an empty text | 12 |
| `GetData s, vbString, -1` | an empty text and error 10014, "Invalid argument" | 12 |
| `GetData s, vbInteger`, and `vbObject` | a String: the variable's own type counts | 0 |
| `GetData n, vbString`, a Long | a Long, for the same reason | 8 |
| `GetData v, vbLong`, and `vbDate`, `vbByte` | that type, also where `v` held a String | 8, 4, 11 |
| a Date, a Currency, a Single | eight, eight and four bytes | 4, 4, 8 |
| a `String * 5` | the first five characters. The rest is lost | 0 |
| an element of a String array, a Type's String and its Integer | all, all, and 513 | 0, 0, 10 |
| `Text1.Text`, `(s)`, `"text"`, `(k)` with an Integer | nothing changes and there's no error, but the bytes are gone | 0, 0, 0, 10 |
| a fixed `Byte` array, `f(3)` | nothing changes, and the bytes are gone | 0 |
| a String array, an Integer array, an `Object` that is Nothing, a Variant that holds Null, a control or an array | error 40018 | 12 |

- **With fewer bytes than the number needs,** two for a Long or none at all, there's no error, the number stays as it was, and the bytes stay too.
- **With nothing there,** a `Byte` array has a `UBound` of -1, and an empty Variant becomes such an array.
- **`GetData v, vbObject`** ended the program that asked, without a word. So no type after it was asked.

**A text is read with the computer's code page:** on 1252, byte 128 is `ChrW$(8364)`. A zero byte is `Chr$(0)`, in the middle of the text.

### What is sent

| `SendData` | On the line |
|---|---|
| `"abc"` | 61 62 63 |
| `ChrW$(233) & ChrW$(8364) & ChrW$(1488) & ChrW$(0) & "z"` | E9 80 3F 00 7A: the code page, and `?` for what it doesn't have |
| a `Byte` array | its bytes |
| an Integer, a Long, a Double, a Boolean, a Byte, a Currency | 2, 4, 8, 2, 1 and 8 bytes, the lowest first. True is FF FF |
| a Date, a Single, a `String * 5` with "ab" | eight bytes, four, and "ab" with three spaces |
| `CVErr(5)` | 05 00 0A 80, the Long `&H800A0005` |
| a Variant with a `Byte` array | its bytes |
| `Text1`, and an `Object` that holds it | its text |
| `""`, `Null`, `Nothing`, a `Byte` array without bounds, a `Collection` | nothing, no event and no error |
| `Empty`, a Decimal, an Integer, Long, String or Variant array, a Variant that holds `Text1` | error 40018, "Unsupported variant types" |
| `"one"`, then `"two"` at once | `onetwo`, with one `SendProgress` 6, 0 and one `SendComplete` |
| a million bytes | `SendProgress` 1000000, 0, or 851968, 148032 and then 148032, 0. One `SendComplete` |
| `"goodbye"`, then `Close` | **nothing**. The other side sees a connection that closes |
| a million bytes, then `Close` | nothing |
| three million bytes to a side that reads slowly | `SendProgress` 131072, 2868928, then 65536 more each time. `SendData` has long returned |
| ... and `SendData` twice more before that's done | no error. All 3,000,011 bytes arrive, with one `SendComplete` at the end |
| ... and `Close` after a second | `State` 0. The 131072 bytes that had gone out arrive, and the rest doesn't |
| `"still here"`, then `Unload Me` | nothing |
| `"ORDER"`, then `MsgBox`, `InputBox` or a CommonDialog's `ShowOpen` | the other side has it before anybody clicks. `SendProgress` and `SendComplete` come while the window is up |
| `"ORDER"`, then a run-time error in a made program | the other side has it before anybody clicks. Neither event comes, and the program ends with OK |

`SendData` returns at once, with `State` 7. `SendProgress` and then `SendComplete` come in the next `DoEvents`.

### The other side goes

| Other side, or program | VB6 |
|---|---|
| It closes | the `Close` event, with `State` 8, which stays 8 until the program calls `Close` |
| It sends and closes at once | `DataArrival`, then `Close`. **What `DataArrival` didn't fetch is lost:** after the `Close` event `GetData` and `PeekData` are error 40006, though `BytesReceived` still counts it |
| It closes, and a class has the same Winsock in a `WithEvents` variable. The form's handler calls `Close` | the class's `Close` event still comes, after the form's. `State` is 0 there |
| It resets the connection | the `Close` event with `State` 8. No `Error` |
| `SendData` after that | error 40006 |
| `Connect` after that, without `Close` | error 40020, and `State` stays 8 |

### Errors in the code

| Program | VB6 |
|---|---|
| `Close` when closed | nothing |
| `SendData`, `GetData`, `PeekData` when closed, or after the `Close` event; `SendData` before the `Connect` event | 40006, and the variable keeps what it had |
| `Connect` when connected, or after an `Error` or a `Close` event, without `Close` | 40020 |
| `RemoteHost`, `RemotePort`, `LocalPort`, `Protocol` or `Bind` when connected | 40020, and the old value stays |
| `Listen` when connected | 10037 |
| `Connect` to port 0 | 10049, and `State` 1 |
| `RemotePort = 70000`, and -1 | 40014, and the old value stays |
| `LocalPort = 70000` and -1, `Protocol = 2` | 380, and the old value stays |
| `RemotePort = "abc"`, `RemoteHost = Null` | 13, and 94 |
| `Connect "127.0.0.1", "abc"`, and with 70000 | 40018, and 40014 |
| `LocalPort` set to a port that another control listens on, then `Connect` | 10048, "Address in use", and `State` 0 |
| `Accept 5`, not a request | 10038 |

**`Err.Source` is "Winsock"** for each of these that was asked, but for `Protocol = 2` it's the project's name.

**HexIDE differs on purpose for a port that was just used.** After `Close`, a connection's own `LocalPort` stays in use for a while on Linux
(61 seconds, measured) and on macOS (31), and `Connect` from it raises 10048. A system can be told to give such a port back at once, but then a
port that another connection still goes out from looks free too. On Windows the port can be used again at once, for any connection but the same
one. VB6 wasn't asked.

### The `Error` event

- **Nobody listens on the port:** `Error` with 10061 after about two seconds, which is Windows trying again. `State` is 9 until `Close`.
- **The name doesn't exist:** `Error` with 11001, and `State` 9.
- **`SocketHandle` is still a number** in the event.
- **Its arguments:** `Scode` is `&H800A0000` plus the number, `Source` the path of MSWINSCK.OCX, `HelpContext` 0, and `CancelDisplay` True.
- **Only a handler that sets `CancelDisplay` to False gets a box,** with the description, titled with the path of the OCX. One that leaves it alone gets none.
- **A program without an `Error` handler gets no box either.** Nothing says that the connection failed.

### Listening

| Program | VB6 |
|---|---|
| `LocalPort = 7101`, `Listen` | `State` 2. `Listen` on port 0 takes a free port, and `LocalPort` says which until `Close` |
| Somebody connects | that side has its `Connect` event at once, before anything is accepted. The listener has `ConnectionRequest`, with `RemoteHostIP` |
| `Close`, then `Accept requestID` in the handler | `State` 7 |
| `Accept requestID` without `Close` | 40020. The request is lost: the other side has a `Close` event |
| `Load A(n)`, then `A(n).Accept requestID` | `State` 7, `LocalPort` the listener's, `RemoteHost` empty, `RemoteHostIP` the address. The listener goes on listening |
| A handler that accepts nothing | the other side has a `Close` event as soon as the handler ends |
| A second control listens on the same port | 10048, "Address in use" |
| `Bind 7102`, or with `"127.0.0.1"` as well | `State` 1, and then `Listen` works |
| `LocalPort = 7103` before `Connect` | the connection comes from that port |

### UDP

| Program | VB6 |
|---|---|
| `Bind` with `Protocol` 1 | `State` 1 |
| `SendData` without `Bind` | binds to a free port: `State` 1 |
| `"one"`, then `"two22"`, waiting together | `DataArrival` 8, then 5: `bytesTotal` is again all that's waiting. Each `GetData` gives one packet |
| `GetData s, vbString, 2` with six bytes in the packet | error 10040, nothing is read, and the packet is gone |
| `Connect`, and `Listen` | 40020, and 40026 |
| `SendData` to a port where nobody is | no error. `DataArrival` 1 follows, and its `GetData` is 10054 |

### Leaving

`Unload Me` with the connection open runs `Form_Unload` with `State` 7, then `Form_Terminate`. The connection is closed, and no event comes.

### A pause in VB6's IDE

The program ran in the IDE, stopped at a `Stop` in its `Form_Load`, and went on with F5 into a loop with `DoEvents`.

| Program | VB6 |
|---|---|
| no pause | all events, as in a made program |
| "AAA", "BBBB" and "CCCCC" come during the pause | after it `BytesReceived` is 12, and `GetData` gives them. No `DataArrival` comes for them |
| the pause is right after `Connect` | after it `State` is 7, without a `Connect` event |
| the other side sends and closes during the pause | after it `State` is 8, without a `Close` event, and `GetData` is error 40006 |
| "DD" is sent after the program has gone on | **it never arrives,** not in an event, not in `BytesReceived` and not in `GetData`, for the three to five seconds asked. Also when nothing had come during the pause, and when all had been fetched before it |

**`TypeName`** is Integer for `State`, and Long for `LocalPort`, `RemotePort`, `Protocol`, `BytesReceived` and `SocketHandle`.

**Not asked:** a pause in an event's own procedure; the other side closing after the program has gone on; more than 64 MB; anything over a real network.

## A Winsock, an Internet Transfer control and an MSComm on a form (2026-12-26, #6394, #6395, #9039, IDE and `/make`, SP6)

**The question.** What do these three have in common with other controls: which members does VB6 give them, how does it save them, and what are they as a value?

**The probe.** MSWINSCK.OCX and MSINET.OCX 6.01.9782, MSCOMM32.OCX 6.00.8169, in four programs, and a form, an MDI form and a UserControl that VB6's IDE saved.

- **What VB6 gives every control:** the 60 questions of [the members every control has](the-members-every-control-has.md), late-bound, for each of the three. **All 180 answers are the CommonDialog's.** They have `Name`, `Index`, `Tag` and `Parent`. `Left` and `Top` are 393 to read and 382 to set. All others are 438.
- **`TypeName`** is `Winsock`, `Inet` and `MSComm`. `TypeOf` knows them by these names, and a Winsock as `MSWinsockLib.Winsock` too.
- **As a value, each is its default member:** a Winsock its `RemoteHost`, an Inet its `URL`, an MSComm its `CommPort`. Assigned to, the Winsock and the Inet take a text.
- **`Load W(1)`** gives the new one what the first one has now, set by code or not.
- **`Controls.Add("MSWinsockLib.Winsock", "x")`** is error 739, which names the ProgID to use: `MSWinsock.Winsock.1`. With that it works.
- **Their constants,** from the type libraries: 49, 126 and 48. The program read five of them.

**What VB6 writes to the form's file,** after `_ExtentX`, `_ExtentY` and `_Version` (393216), in this order, each only where it isn't the default:

| Control | Lines | Extents of one without any |
|---|---|---|
| Winsock | `Protocol`, `RemoteHost`, `RemotePort`, `LocalPort` | 741 and 741 |
| Inet | `AccessType`, `Protocol`, `RemoteHost`, `RemotePort`, `URL`, `Proxy`, `Document`, `UserName`, `Password`, `RequestTimeout` | 2646 and 1323 |
| MSComm | `CommPort`, `DTREnable`, `Handshaking`, `InBufferSize`, `InputLen`, `NullDiscard`, `OutBufferSize`, `ParityReplace`, `RThreshold`, `RTSEnable`, `BaudRate`, `ParitySetting`, `DataBits`, `StopBits`, `SThreshold`, `EOFEnable`, `InputMode` | 2646 and 1323 |

`DTREnable = -1` is kept where the file has it, though it's the default. An MSComm's `Settings` isn't in the file: it's the four lines from `BaudRate` on. The saves
are in `corpus/inbox-controls/saved/network`.
