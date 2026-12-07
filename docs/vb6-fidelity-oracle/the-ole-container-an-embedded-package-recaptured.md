## The OLE container: an embedded Package, recaptured (2026-12-07, #858, IDE, SP6)

**Why again.** The first capture of an embedded container, in `the-ole-container-the-data-control-and-two-controls-with-one-name.md`
(#856), renamed the control `s` by a stray keystroke, and #858 asks for a recapture with the name left as `OLE1`. It
also had one `.frx` sample, so its header reading rested on arithmetic fitting one record. This capture is the second
sample, and it keeps no profile path: see "The temp copy" below.

**The probe.**
- **The software:** VB6 6.00.9782 (SP6) on the oracle guest's console session, driven by keys and clicks.
- **The form:** the hand-written empty container from the #856 page's IDE save, with `SourceDoc` pointing at a one-line
  text file in a neutral folder, `C:\ole\note.txt`.
- **The steps:**
  1. Open the project, and show the designer with Shift+F7.
  2. Click the container to select it, and right-click it.
  3. Choose Create Embedded Object.
  4. Save with Ctrl+S.
- **The menu,** with the container selected and right-clicked: Cut, Copy, Paste (disabled), Delete, Bring To Front and
  Send To Back (both disabled), then Insert Object..., Paste Special... and Create Embedded Object.
- **The embed:** no dialog or server window opened, and the IDE stayed in front.

**The `.frm` VB6 wrote,** 949 bytes, CRLF, SHA-256 `e53969881813883872b7f5dc06e45459a8f47488c32dcf4ef9c2255f1bfe8e24`:

```
VERSION 5.00
Begin VB.Form Form1 
   Caption         =   "Form1"
   ClientHeight    =   3195
   ClientLeft      =   60
   ClientTop       =   345
   ClientWidth     =   4680
   LinkTopic       =   "Form1"
   ScaleHeight     =   3195
   ScaleWidth      =   4680
   StartUpPosition =   3  'Windows Default
   Begin VB.OLE OLE1 
      AutoActivate    =   0  'Manual
      Class           =   "Package"
      DisplayType     =   1  'Icon
      Height          =   1335
      Left            =   360
      OleObjectBlob   =   "Form1.frx":0000
      OLETypeAllowed  =   1  'Embedded
      SizeMode        =   1  'Stretch
      SourceDoc       =   "C:\ole\note.txt"
      TabIndex        =   0
      Top             =   240
      Width           =   2175
   End
End
Attribute VB_Name = "Form1"
Attribute VB_GlobalNameSpace = False
Attribute VB_Creatable = False
Attribute VB_PredeclaredId = True
Attribute VB_Exposed = False
```

- **`OleObjectBlob` sits between `Left` and `OLETypeAllowed`,** as in the first capture. That is case-insensitive name
  order, where an ordinal sort would put `OLETypeAllowed` first.
- **`Begin` lines end with a space,** as VB6 writes them.

**The `.frx` VB6 wrote,** 2584 bytes, the same size as the first capture's, SHA-256
`2fa2445c71cb8115debec46e3d0540771ab43d2746a75e8fd1f9d51fffcbf142`. Its bytes, in base64:

```
GAAACgAAYP9Khl+G3QFA1L6KX4bdAQAA0M8R4KGxGuEAAAAAAAAAAAAAAAAAAAAAPgADAP7/CQAGAAAAAAAAAAAAAAABAAAAAQAA
AAAAAAAAEAAAAgAAAAEAAAD+////AAAAAAAAAAD/////////////////////////////////////////////////////////////
////////////////////////////////////////////////////////////////////////////////////////////////////
////////////////////////////////////////////////////////////////////////////////////////////////////
////////////////////////////////////////////////////////////////////////////////////////////////////
////////////////////////////////////////////////////////////////////////////////////////////////////
////////////////////////////////////////////////////////////////////////////////////////////////////
///////////////9/////v////7////+////////////////////////////////////////////////////////////////////
////////////////////////////////////////////////////////////////////////////////////////////////////
////////////////////////////////////////////////////////////////////////////////////////////////////
////////////////////////////////////////////////////////////////////////////////////////////////////
////////////////////////////////////////////////////////////////////////////////////////////////////
////////////////////////////////////////////////////////////////////////////////////////////////////
/////////////////////////////////////////////////////////////////////////////////////////////////1IA
bwBvAHQAIABFAG4AdAByAHkAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAWAAUA//////////8B
AAAADAADAAAAAADAAAAAAAAARgAAAAAAAAAAAAAAAEDUvopfht0BAwAAAEABAAAAAAAAAQBPAGwAZQAxADAATgBhAHQAaQB2AGUA
AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABoAAgECAAAA//////////8AAAAAAAAAAAAAAAAAAAAAAAAA
AAAAAAAAAAAAAAAAAAAAAAACAAAAsQAAAAAAAAABAEMAbwBtAHAATwBiAGoAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA
AAAAAAAAAAAAAAAAAAAAAAAAEgACAP///////////////wAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABM
AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA
////////////////AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAQAAAP7///8DAAAABAAA
AP7/////////////////////////////////////////////////////////////////////////////////////////////////
////////////////////////////////////////////////////////////////////////////////////////////////////
////////////////////////////////////////////////////////////////////////////////////////////////////
////////////////////////////////////////////////////////////////////////////////////////////////////
////////////////////////////////////////////////////////////////////////////////////////////////////
////////////////////////////////////////////////////////////////////////////////////////////////////
//////////////////////////////////////////////////////////////8BAP7/AwoAAP////8MAAMAAAAAAMAAAAAAAABG
DAAAAE9MRSBQYWNrYWdlAAAAAAAIAAAAUGFja2FnZQD0ObJxAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA
AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAK0AAAACAG5vdGUudHh0AEM6XG9sZVxub3RlLnR4dAAAAAMAGAAAAEM6XG9sZVx0bXBc
bm90ZSAoMikudHh0AAYAAABub3RlDQoXAAAAQwA6AFwAbwBsAGUAXAB0AG0AcABcAG4AbwB0AGUAIAAoADIAKQAuAHQAeAB0AAgA
AABuAG8AdABlAC4AdAB4AHQADwAAAEMAOgBcAG8AbABlAFwAbgBvAHQAZQAuAHQAeAB0AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA
AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA
AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA
AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA/w==
```

**The record's header, now on two samples.** The first 24 bytes here are
`18 00 00 0A 00 00 60 FF 4A 86 5F 86 DD 01 40 D4 BE 8A 5F 86 DD 01 00 00`, and a compound file (`D0 CF 11 E0 A1 B1 1A E1`)
follows at 0x18.

**Corrected, 2026-12-07.** This page's first version gave `18 00 00 0A 00 00 A0 FA E1 59 5F 86 DD 01 80 65 3D 5E 5F 86
DD 01 00 00` here. Those are the header bytes of the discarded 15:26 run, not of the `.frx` above, and they sat beside
this capture's times. A Codex lane's run for #858 found the mismatch by decoding the base64. The base64 and both
SHA-256s were right throughout. The line above is read from the published bytes.

| Bytes | First capture (#856) | This capture | Reading |
|---|---|---|---|
| 0-1 | 24 | 24 | the header's own length |
| 2-5 | 2560 | 2560 | the length of the rest, the compound file |
| 6-13 | a FILETIME | 15:27:52.406 UTC | **when the object was embedded:** about 7 seconds before the save, when Create Embedded Object was chosen |
| 14-21 | a FILETIME, matching the save | 15:27:59.876 UTC | **when the form was saved:** it matches the `.frx`'s last-write time |
| 22-23 | 0 | 0 | |

The first capture's two FILETIMEs were 81 seconds apart, which fits the same reading. An earlier run of this probe,
discarded for the reason below, gave the same shape: 15:26:37.898 and 15:26:45.208, the second its file's write time.

**The temp copy.** A Package keeps the path of the temporary copy it made of the source file. The first run here put it
under the guest profile's temp folder, with the account name in it. So the run was repeated with `TEMP` and `TMP`
pointed at `C:\ole\tmp` for the IDE, and the record above holds `C:\ole\tmp\note (2).txt`. It also holds `note.txt` and
`C:\ole\note.txt`, as ANSI strings and again as UTF-16.

**VB6's re-save of the same form is not byte-stable.** The capture was opened again, a comment typed into its code, and
the form saved with Ctrl+S. The `.frx` stayed 2584 bytes (SHA-256
`cb1764fecc911feaf7d4b77a88425bbbe69d0f3c30b1d5e120c8930728df20b6`), and 10 bytes differed:
- **4 bytes of the header's save FILETIME (14-17):** the new save time, 15:28:16.821 UTC. The embed FILETIME (6-13) was
  unchanged.
- **4 bytes at 1156-1159:** a modified time in the compound file's Root Entry, whose directory entry starts at 1048.
  It moved to the save time too.
- **1 byte at 2256 and 1 at 2311:** the temp copy's name, `note (2).txt` in the capture and `note (3).txt` in the
  re-save, in its ANSI and UTF-16 forms. Loading the form made a new temp copy.

So no save of HexIDE's can match VB6's next save byte for byte, and a round-trip test can only ask for the record as
read.

**The empty container, saved whole.** #856's section prints only the container's block of its IDE save, so it can't be
rebuilt as a file. This is VB6's own save of the same hand-written empty container, made earlier in the same session, before
the embed.
- **How it was made:** the project was opened in the IDE, with the code window showing and the designer never opened.
  A comment line, `'probe`, was typed into the code, and the form was saved with Ctrl+S.
- **What it wrote:** 915 bytes, CRLF, SHA-256 `2abefec58a5735294908f6e42ef1f7bbdb3a7ee93b1d2049e401a92d296b0b73`, and no
  `.frx`. The folder held none before the save, and none after.
- **The file:** below, verbatim. It ends with the typed comment and an empty line, and its two `Begin` lines end with a
  space.

```
VERSION 5.00
Begin VB.Form Form1 
   Caption         =   "Form1"
   ClientHeight    =   3195
   ClientLeft      =   60
   ClientTop       =   345
   ClientWidth     =   4680
   LinkTopic       =   "Form1"
   ScaleHeight     =   3195
   ScaleWidth      =   4680
   StartUpPosition =   3  'Windows Default
   Begin VB.OLE OLE1 
      AutoActivate    =   0  'Manual
      Class           =   "Package"
      DisplayType     =   1  'Icon
      Height          =   1335
      Left            =   360
      OLETypeAllowed  =   1  'Embedded
      SizeMode        =   1  'Stretch
      SourceDoc       =   "C:\ole\note.txt"
      TabIndex        =   0
      Top             =   240
      Width           =   2175
   End
End
Attribute VB_Name = "Form1"
Attribute VB_GlobalNameSpace = False
Attribute VB_Creatable = False
Attribute VB_PredeclaredId = True
Attribute VB_Exposed = False
'probe

```

**Also seen:**
- With the container selected, Shift+F10 opened the form's context menu (View Code, Menu Editor..., Lock Controls,
  Paste, Properties, Update UserControls), not the container's. Only a right-click on the container opened its own.
- Pressing Tab in the designer straight after Shift+F7 didn't select the container: the Properties window still
  showed Form1.

**Not measured:**
- a container whose object is linked rather than embedded;
- any class other than Package;
- the run time with this object, and the container's events.
