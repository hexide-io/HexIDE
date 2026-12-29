### Typed variables, over the built-ins (2026-12-23, /make, native and p-code, SP6)

One part of [every built-in over one grid of values](every-built-in-over-one-grid-of-values.md), which has the probe and the key to a result. A typed variable doesn't always give what a Variant with the same value does, so these rows name the variables.
4,532 rows. Native code and p-code differ in two, where the page has p-code's: `TypeName(b * b)` is Byte in native code and error 6 in p-code, and `Choose(CDbl("1E39"), 11, 22, 33)` is Null in native code and error 6 in p-code.

**The variables.** `i` is an Integer 7, `g` a Long 100000, `b` a Byte 200, `c` a Currency 2.5, `d` a Double 10000000000, `f` a Single 1.5, `s` a String "True", `o` a Boolean True and `dt` the Date 2026-12-22.
`vi`, `vg` and so on are Variants with the same values, `vt` has the date, `vm` a Decimal 1.5, `ve` Empty and `vn` Null. A row that starts with assignments made them first.

#### Typed variables against Variants

```text
CDate(d) -> E6
CVDate(d) -> E13
Year(d) -> E13
Hour(d) -> E13
FormatDateTime(d) -> E6
DateAdd("d", 1, d) -> E13
DateDiff("d", d, dt) -> E13
Weekday(d) -> E13
CDate(vd) -> E13
CVDate(vd) -> E13
Year(vd) -> E13
Hour(vd) -> E13
FormatDateTime(vd) -> E6
DateAdd("d", 1, vd) -> E13
DateDiff("d", vd, dt) -> E13
Weekday(vd) -> E13
CDate(3000000#) -> E6
CVDate(3000000#) -> E13
Year(3000000#) -> E13
Hour(3000000#) -> E13
FormatDateTime(3000000#) -> E6
DateAdd("d", 1, 3000000#) -> E13
DateDiff("d", 3000000#, dt) -> E13
Weekday(3000000#) -> E13
CDate(g * 100) -> E6
CVDate(g * 100) -> E13
Year(g * 100) -> E13
Hour(g * 100) -> E13
FormatDateTime(g * 100) -> E6
DateAdd("d", 1, g * 100) -> E13
DateDiff("d", g * 100, dt) -> E13
Weekday(g * 100) -> E13
CDate(3000000&) -> E6
CVDate(3000000&) -> E13
Year(3000000&) -> E13
Hour(3000000&) -> E13
FormatDateTime(3000000&) -> E6
DateAdd("d", 1, 3000000&) -> E13
DateDiff("d", 3000000&, dt) -> E13
Weekday(3000000&) -> E13
CDate(-657435#) -> E6
CVDate(-657435#) -> E13
Year(-657435#) -> E13
Hour(-657435#) -> E13
FormatDateTime(-657435#) -> E6
DateAdd("d", 1, -657435#) -> E13
DateDiff("d", -657435#, dt) -> E13
Weekday(-657435#) -> E13
CDate(2958466#) -> E6
CVDate(2958466#) -> E13
Year(2958466#) -> E13
Hour(2958466#) -> E13
FormatDateTime(2958466#) -> E6
DateAdd("d", 1, 2958466#) -> E13
DateDiff("d", 2958466#, dt) -> E13
Weekday(2958466#) -> E13
CDate(2958465.5) -> T2958465.5
CVDate(2958465.5) -> T2958465.5
Year(2958465.5) -> I9999
Hour(2958465.5) -> I12
FormatDateTime(2958465.5) -> '31/12/9999{32}12:00:00'
DateAdd("d", 1, 2958465.5) -> E5
DateDiff("d", 2958465.5, dt) -> L-2912087
Weekday(2958465.5) -> I6
o \ "12" -> True
o \ vs -> I1
o Mod "12" -> False
o Mod vs -> I0
o And "12" -> L12
o And vs -> True
o + "12" -> D11
o + vs -> E13
o * "12" -> D-12
o * vs -> E13
o / "12" -> D-8.33333333333333E-02
o / vs -> E13
vo \ "12" -> L0
vo \ vs -> I1
vo Mod "12" -> L-1
vo Mod vs -> I0
vo And "12" -> L12
vo And vs -> True
vo + "12" -> D11
vo + vs -> E13
vo * "12" -> D-12
vo * vs -> E13
vo / "12" -> D-8.33333333333333E-02
vo / vs -> E13
True \ "12" -> True
True \ vs -> I1
True Mod "12" -> False
True Mod vs -> I0
True And "12" -> L12
True And vs -> True
True + "12" -> D11
True + vs -> E13
True * "12" -> D-12
True * vs -> E13
True / "12" -> D-8.33333333333333E-02
True / vs -> E13
i \ s -> E13
i \ vs -> I-7
i \ "False" -> E13
i \ "TRUE" -> E13
i \ " true " -> E13
i Mod s -> E13
i Mod vs -> I0
i Mod "False" -> E13
i Mod "TRUE" -> E13
i Mod " true " -> E13
i And s -> E13
i And vs -> I7
i And "False" -> E13
i And "TRUE" -> E13
i And " true " -> E13
i Or s -> E13
i Or vs -> I-1
i Or "False" -> E13
i Or "TRUE" -> E13
i Or " true " -> E13
vi \ s -> I-7
vi \ vs -> I-7
vi \ "False" -> E11
vi \ "TRUE" -> I-7
vi \ " true " -> E13
vi Mod s -> I0
vi Mod vs -> I0
vi Mod "False" -> E11
vi Mod "TRUE" -> I0
vi Mod " true " -> E13
vi And s -> I7
vi And vs -> I7
vi And "False" -> I0
vi And "TRUE" -> I7
vi And " true " -> E13
vi Or s -> I-1
vi Or vs -> I-1
vi Or "False" -> I7
vi Or "TRUE" -> I-1
vi Or " true " -> E13
b \ s -> E13
b \ vs -> I-200
b \ "False" -> E13
b \ "TRUE" -> E13
b \ " true " -> E13
b Mod s -> E13
b Mod vs -> I0
b Mod "False" -> E13
b Mod "TRUE" -> E13
b Mod " true " -> E13
b And s -> E13
b And vs -> I200
b And "False" -> E13
b And "TRUE" -> E13
b And " true " -> E13
b Or s -> E13
b Or vs -> I-1
b Or "False" -> E13
b Or "TRUE" -> E13
b Or " true " -> E13
vb \ s -> I-200
vb \ vs -> I-200
vb \ "False" -> E11
vb \ "TRUE" -> I-200
vb \ " true " -> E13
vb Mod s -> I0
vb Mod vs -> I0
vb Mod "False" -> E11
vb Mod "TRUE" -> I0
vb Mod " true " -> E13
vb And s -> I200
vb And vs -> I200
vb And "False" -> I0
vb And "TRUE" -> I200
vb And " true " -> E13
vb Or s -> I-1
vb Or vs -> I-1
vb Or "False" -> I200
vb Or "TRUE" -> I-1
vb Or " true " -> E13
g \ s -> E13
g \ vs -> L-100000
g \ "False" -> E13
g \ "TRUE" -> E13
g \ " true " -> E13
g Mod s -> E13
g Mod vs -> L0
g Mod "False" -> E13
g Mod "TRUE" -> E13
g Mod " true " -> E13
g And s -> E13
g And vs -> L100000
g And "False" -> E13
g And "TRUE" -> E13
g And " true " -> E13
g Or s -> E13
g Or vs -> L-1
g Or "False" -> E13
g Or "TRUE" -> E13
g Or " true " -> E13
vg \ s -> L-100000
vg \ vs -> L-100000
vg \ "False" -> E11
vg \ "TRUE" -> L-100000
vg \ " true " -> E13
vg Mod s -> L0
vg Mod vs -> L0
vg Mod "False" -> E11
vg Mod "TRUE" -> L0
vg Mod " true " -> E13
vg And s -> L100000
vg And vs -> L100000
vg And "False" -> L0
vg And "TRUE" -> L100000
vg And " true " -> E13
vg Or s -> L-1
vg Or vs -> L-1
vg Or "False" -> L100000
vg Or "TRUE" -> L-1
vg Or " true " -> E13
f \ s -> E13
f \ vs -> L-2
f \ "False" -> E13
f \ "TRUE" -> E13
f \ " true " -> E13
f Mod s -> E13
f Mod vs -> L0
f Mod "False" -> E13
f Mod "TRUE" -> E13
f Mod " true " -> E13
f And s -> E13
f And vs -> L2
f And "False" -> E13
f And "TRUE" -> E13
f And " true " -> E13
f Or s -> E13
f Or vs -> L-1
f Or "False" -> E13
f Or "TRUE" -> E13
f Or " true " -> E13
c \ s -> E13
c \ vs -> L-2
c \ "False" -> E13
c \ "TRUE" -> E13
c \ " true " -> E13
c Mod s -> E13
c Mod vs -> L0
c Mod "False" -> E13
c Mod "TRUE" -> E13
c Mod " true " -> E13
c And s -> E13
c And vs -> L2
c And "False" -> E13
c And "TRUE" -> E13
c And " true " -> E13
c Or s -> E13
c Or vs -> L-1
c Or "False" -> E13
c Or "TRUE" -> E13
c Or " true " -> E13
vm \ s -> L-2
vm \ vs -> L-2
vm \ "False" -> E11
vm \ "TRUE" -> L-2
vm \ " true " -> E13
vm Mod s -> L0
vm Mod vs -> L0
vm Mod "False" -> E11
vm Mod "TRUE" -> L0
vm Mod " true " -> E13
vm And s -> L2
vm And vs -> L2
vm And "False" -> L0
vm And "TRUE" -> L2
vm And " true " -> E13
vm Or s -> L-1
vm Or vs -> L-1
vm Or "False" -> L2
vm Or "TRUE" -> L-1
vm Or " true " -> E13
dt \ s -> E13
dt \ vs -> L-46378
dt \ "False" -> E13
dt \ "TRUE" -> E13
dt \ " true " -> E13
dt Mod s -> E13
dt Mod vs -> L0
dt Mod "False" -> E13
dt Mod "TRUE" -> E13
dt Mod " true " -> E13
dt And s -> E13
dt And vs -> L46378
dt And "False" -> E13
dt And "TRUE" -> E13
dt And " true " -> E13
dt Or s -> E13
dt Or vs -> L-1
dt Or "False" -> E13
dt Or "TRUE" -> E13
dt Or " true " -> E13
vt \ s -> L-46378
vt \ vs -> L-46378
vt \ "False" -> E11
vt \ "TRUE" -> L-46378
vt \ " true " -> E13
vt Mod s -> L0
vt Mod vs -> L0
vt Mod "False" -> E11
vt Mod "TRUE" -> L0
vt Mod " true " -> E13
vt And s -> L46378
vt And vs -> L46378
vt And "False" -> L0
vt And "TRUE" -> L46378
vt And " true " -> E13
vt Or s -> L-1
vt Or vs -> L-1
vt Or "False" -> L46378
vt Or "TRUE" -> L-1
vt Or " true " -> E13
d \ 3 -> E6
d Mod 3 -> E6
d And 1 -> E6
d Or 1 -> E6
Not (d) -> E6
3 \ (d) -> E6
vd \ 3 -> E6
vd Mod 3 -> E6
vd And 1 -> E6
vd Or 1 -> E6
Not (vd) -> E6
3 \ (vd) -> E6
c * 1E9 \ 3 -> E6
c * 1E9 Mod 3 -> E6
c * 1E9 And 1 -> E6
c * 1E9 Or 1 -> E6
Not (c * 1E9) -> E6
3 \ (c * 1E9) -> E6
-2147483648.5 \ 3 -> L-715827882
-2147483648.5 Mod 3 -> L-2
-2147483648.5 And 1 -> L0
-2147483648.5 Or 1 -> L-2147483647
Not (-2147483648.5) -> L2147483647
3 \ (-2147483648.5) -> L0
2147483647.4 \ 3 -> L715827882
2147483647.4 Mod 3 -> L1
2147483647.4 And 1 -> L1
2147483647.4 Or 1 -> L2147483647
Not (2147483647.4) -> L-2147483648
3 \ (2147483647.4) -> L0
2147483647.5 \ 3 -> E6
2147483647.5 Mod 3 -> E6
2147483647.5 And 1 -> E6
2147483647.5 Or 1 -> E6
Not (2147483647.5) -> E6
3 \ (2147483647.5) -> E6
vm * 1E15 \ 3 -> E6
vm * 1E15 Mod 3 -> E6
vm * 1E15 And 1 -> E6
vm * 1E15 Or 1 -> E6
Not (vm * 1E15) -> E6
3 \ (vm * 1E15) -> E6
dt + i -> T46385
dt - i -> T46371
i - dt -> T-46371
dt * i -> D324646
dt / i -> D6625.42857142857
dt + vi -> T46385
dt - vi -> T46371
vi - dt -> T-46371
dt * vi -> D324646
dt / vi -> D6625.42857142857
dt + o -> T46377
dt - o -> T46379
o - dt -> T-46379
dt * o -> D-46378
dt / o -> D-46378
dt + vo -> T46377
dt - vo -> T46379
vo - dt -> T-46379
dt * vo -> D-46378
dt / vo -> D-46378
dt + b -> T46578
dt - b -> T46178
b - dt -> T-46178
dt * b -> D9275600
dt / b -> D231.89
dt + ve -> T46378
dt - ve -> T46378
ve - dt -> T-46378
dt * ve -> D0
dt / ve -> E11
dt + c -> T46380.5
dt - c -> T46375.5
c - dt -> T-46375.5
dt * c -> D115945
dt / c -> D18551.2
dt + vc -> T46380.5
dt - vc -> T46375.5
vc - dt -> T-46375.5
dt * vc -> D115945
dt / vc -> D18551.2
dt + f -> T46379.5
dt - f -> T46376.5
f - dt -> T-46376.5
dt * f -> D69567
dt / f -> D30918.6666666667
dt + vm -> M46379.5
dt - vm -> M46376.5
vm - dt -> M-46376.5
dt * vm -> M69567
dt / vm -> M30918.666666666666666666666667
dt + dt -> T92756
dt - dt -> D0
dt * dt -> D2150918884
dt / dt -> D1
dt + vt -> T92756
dt - vt -> D0
vt - dt -> D0
dt * vt -> D2150918884
dt / vt -> D1
dt + "2" -> T46380
dt - "2" -> T46376
"2" - dt -> T-46376
dt * "2" -> D92756
dt / "2" -> D23189
dt + vs -> E13
dt - vs -> E13
vs - dt -> E13
dt * vs -> E13
dt / vs -> E13
dt + s -> E13
dt - s -> E13
s - dt -> E13
dt * s -> E13
dt / s -> E13
vt + i -> T46385
vt - i -> T46371
i - vt -> T-46371
vt * i -> D324646
vt / i -> D6625.42857142857
vt + vi -> T46385
vt - vi -> T46371
vi - vt -> T-46371
vt * vi -> D324646
vt / vi -> D6625.42857142857
vt + o -> T46377
vt - o -> T46379
o - vt -> T-46379
vt * o -> D-46378
vt / o -> D-46378
vt + vo -> T46377
vt - vo -> T46379
vo - vt -> T-46379
vt * vo -> D-46378
vt / vo -> D-46378
vt + b -> T46578
vt - b -> T46178
b - vt -> T-46178
vt * b -> D9275600
vt / b -> D231.89
vt + ve -> T46378
vt - ve -> T46378
ve - vt -> T-46378
vt * ve -> D0
vt / ve -> E11
vt + c -> T46380.5
vt - c -> T46375.5
c - vt -> T-46375.5
vt * c -> D115945
vt / c -> D18551.2
vt + vc -> T46380.5
vt - vc -> T46375.5
vc - vt -> T-46375.5
vt * vc -> D115945
vt / vc -> D18551.2
vt + f -> T46379.5
vt - f -> T46376.5
f - vt -> T-46376.5
vt * f -> D69567
vt / f -> D30918.6666666667
vt + vm -> M46379.5
vt - vm -> M46376.5
vm - vt -> M-46376.5
vt * vm -> M69567
vt / vm -> M30918.666666666666666666666667
vt + dt -> T92756
vt * dt -> D2150918884
vt / dt -> D1
vt + vt -> T92756
vt - vt -> D0
vt * vt -> D2150918884
vt / vt -> D1
vt + "2" -> T46380
vt - "2" -> T46376
"2" - vt -> T-46376
vt * "2" -> D92756
vt / "2" -> D23189
vt + vs -> E13
vt - vs -> E13
vs - vt -> E13
vt * vs -> E13
vt / vs -> E13
vt + s -> E13
vt - s -> E13
s - vt -> E13
vt * s -> E13
vt / s -> E13
dt - 3000000# -> E6
vt - 3000000# -> D-2953622
3000000# + dt -> T3046378
3000000# - dt -> T2953622
3000000 - vt -> T2953622
vd - dt -> D9999953622
d - dt -> T9999953622
dt + vd -> D10000046378
dt + d -> E6
-dt -> T-46378
-vt -> T-46378
Abs(dt) -> T46378
Int(dt) -> T46378
Fix(vt) -> T46378
Round(dt) -> T46378
Round(vt) -> T46378
Sgn(dt) -> I1
Abs(vt) -> T46378
ve + b -> Y200
b + ve -> Y200
ve - b -> I-200
ve * b -> Y0
b * ve -> Y0
ve + vb -> Y200
vb + vb -> I400
b + vb -> I400
ve \ b -> I0
ve Mod b -> I0
ve / b -> D0
ve ^ b -> D0
ve + i -> I7
ve + o -> I-1
ve + s -> 'True'
ve * vs -> E13
ve + dt -> T46378
vn + i -> Null
vn * i -> Null
vn \ i -> Null
i ^ vn -> Null
vn And i -> Null
vn Xor i -> Null
vn = i -> Null
vn & i -> '7'
vn + vi -> Null
vn * vi -> Null
vn \ vi -> Null
vi ^ vn -> Null
vn And vi -> Null
vn Xor vi -> Null
vn = vi -> Null
vn & vi -> '7'
vn + "12" -> Null
vn * "12" -> Null
vn \ "12" -> Null
"12" ^ vn -> Null
vn And "12" -> Null
vn Xor "12" -> Null
vn = "12" -> Null
vn & "12" -> '12'
vn + "x" -> Null
vn * "x" -> E13
vn \ "x" -> E13
"x" ^ vn -> E13
vn And "x" -> E13
vn Xor "x" -> E13
vn = "x" -> Null
vn & "x" -> 'x'
vn + vs -> Null
vn * vs -> E13
vn \ vs -> Null
vs ^ vn -> E13
vn And vs -> Null
vn Xor vs -> Null
vn = vs -> Null
vn & vs -> 'True'
vn + o -> Null
vn * o -> Null
vn \ o -> Null
o ^ vn -> Null
vn And o -> Null
vn Xor o -> Null
vn = o -> Null
vn & o -> 'True'
vn + dt -> Null
vn * dt -> Null
vn \ dt -> Null
dt ^ vn -> Null
vn And dt -> Null
vn Xor dt -> Null
vn = dt -> Null
vn & dt -> '22/12/2026'
vn + d -> Null
vn * d -> Null
vn \ d -> E6
d ^ vn -> Null
vn And d -> E6
vn Xor d -> E6
vn = d -> Null
vn & d -> '10000000000'
vn + vd -> Null
vn * vd -> Null
vn \ vd -> E6
vd ^ vn -> Null
vn And vd -> E6
vn Xor vd -> E6
vn = vd -> Null
vn & vd -> '10000000000'
vn + CVErr(3) -> E13
vn * CVErr(3) -> E13
vn \ CVErr(3) -> E13
CVErr(3) ^ vn -> E13
vn And CVErr(3) -> E13
vn Xor CVErr(3) -> E13
vn = CVErr(3) -> E13
vn & CVErr(3) -> E13
vn + ve -> Null
vn * ve -> Null
vn \ ve -> Null
ve ^ vn -> Null
vn And ve -> I0
vn Xor ve -> Null
vn = ve -> Null
vn & ve -> ''
vn + vn -> Null
vn * vn -> Null
vn \ vn -> Null
vn ^ vn -> Null
vn And vn -> Null
vn Xor vn -> Null
vn = vn -> Null
vn & vn -> Null
CByte(True) -> Y255
CInt(True) -> I-1
CCur(True) -> C-1
CDec(True) -> M-1
CSng(True) -> S-1
CByte(o) -> Y255
CInt(o) -> I-1
CCur(o) -> C-1
CDec(o) -> M-1
CSng(o) -> S-1
CByte(vo) -> Y255
CInt(vo) -> I-1
CCur(vo) -> C-1
CDec(vo) -> M-1
CSng(vo) -> S-1
CByte(False) -> Y0
CInt(False) -> I0
CCur(False) -> C0
CDec(False) -> M0
CSng(False) -> S0
CByte("True") -> E13
CInt("True") -> E13
CCur("True") -> E13
CDec("True") -> E13
CSng("True") -> E13
CCur(dt) -> C46378
CDec(dt) -> M46378
CSng(dt) -> S46378
CStr(dt) -> '22/12/2026'
Str(dt) -> '{32}22/12/2026'
Val(dt) -> D22
CCur(vt) -> C46378
CDec(vt) -> M46378
CSng(vt) -> S46378
CStr(vt) -> '22/12/2026'
Str(vt) -> '22/12/2026'
Val(vt) -> D22
CCur(CDate(-1.25)) -> C-1.25
CDec(CDate(-1.25)) -> M-1.25
CSng(CDate(-1.25)) -> S-1.25
CStr(CDate(-1.25)) -> '29/12/1899{32}06:00:00'
Str(CDate(-1.25)) -> '29/12/1899{32}06:00:00'
Val(CDate(-1.25)) -> D29
CCur(CDate(0.1)) -> C.1
CDec(CDate(0.1)) -> M.1
CSng(CDate(0.1)) -> S.1
CStr(CDate(0.1)) -> '02:24:00'
Str(CDate(0.1)) -> '02:24:00'
Val(CDate(0.1)) -> D2
CCur(CDate(1 / 3)) -> C.3333
CDec(CDate(1 / 3)) -> M.333333333333333
CSng(CDate(1 / 3)) -> S.3333333
CStr(CDate(1 / 3)) -> '08:00:00'
Str(CDate(1 / 3)) -> '08:00:00'
Val(CDate(1 / 3)) -> D8
IPmt(0.1, 0, 2, 1000) -> E5
PPmt(0.1, 0, 2, 1000) -> E5
IPmt(0.1, 0, 2, 1000, 0, 1) -> E5
PPmt(0.1, 0, 2, 1000, 0, 1) -> E5
IPmt(0.1, 0.5, 2, 1000) -> D-122.160671787813
PPmt(0.1, 0.5, 2, 1000) -> D-454.029804402663
IPmt(0.1, 0.5, 2, 1000, 0, 1) -> D-111.055156170739
PPmt(0.1, 0.5, 2, 1000, 0, 1) -> D-412.754367638784
IPmt(0.1, 0.999, 2, 1000) -> D-100.045383637111
PPmt(0.1, 0.999, 2, 1000) -> D-476.145092553365
IPmt(0.1, 0.999, 2, 1000, 0, 1) -> D-90.9503487610102
PPmt(0.1, 0.999, 2, 1000, 0, 1) -> D-432.859175048513
IPmt(0.1, 1, 2, 1000) -> D-100
PPmt(0.1, 1, 2, 1000) -> D-476.190476190476
IPmt(0.1, 1, 2, 1000, 0, 1) -> D0
PPmt(0.1, 1, 2, 1000, 0, 1) -> D-523.809523809523
IPmt(0.1, 2, 2, 1000) -> D-52.3809523809524
PPmt(0.1, 2, 2, 1000) -> D-523.809523809523
IPmt(0.1, 2, 2, 1000, 0, 1) -> D-47.6190476190477
PPmt(0.1, 2, 2, 1000, 0, 1) -> D-476.190476190476
IPmt(0.1, 2.9, 2, 1000) -> D-5.46559407639459
PPmt(0.1, 2.9, 2, 1000) -> D-570.724882114081
IPmt(0.1, 2.9, 2, 1000, 0, 1) -> D-4.9687218876315
PPmt(0.1, 2.9, 2, 1000, 0, 1) -> D-518.840801921892
IPmt(0.1, 2.999999, 2, 1000) -> D-5.49168152722546E-05
PPmt(0.1, 2.999999, 2, 1000) -> D-576.19042127366
IPmt(0.1, 2.999999, 2, 1000, 0, 1) -> D-4.9924377572369E-05
PPmt(0.1, 2.999999, 2, 1000, 0, 1) -> D-523.809473885146
IPmt(0.1, 3, 2, 1000) -> E5
PPmt(0.1, 3, 2, 1000) -> E5
IPmt(0.1, 3, 2, 1000, 0, 1) -> E5
PPmt(0.1, 3, 2, 1000, 0, 1) -> E5
DDB(1000, 40000, 3, 1.5) -> D0
DDB(1000, 40000, 3, 1.001) -> D0
DDB(1000, 1000, 3, 1) -> D0
DDB(1000, 1001, 3, 1) -> D-1
DDB(-1000, 0, 3, 1) -> D0
DDB(-1000, 0, 3, 2) -> D0
DDB(-1000, -500, 3, 2) -> E5
DDB(0, 0, 3, 1) -> D0
DDB(0, 10, 3, 1) -> D0
DDB(1000, 0, 3, 1, -1) -> E5
DDB(1000, 0, 3, 1, 0) -> E5
DDB(1000, 0, 3, 0.5) -> D666.666666666667
DDB(1000, 0, 3, 1, vn) -> E94
DDB(vn, 0, 3, 1, "x") -> E94
DDB(1000, 0, 0.5, 1) -> E5
SYD(1000, -100, 5, 2) -> E5
SYD(1000, 0, 5, 5.5) -> E5
SYD(1000, 0, 5, 0.5) -> D366.666666666667
SLN(1000, -100, 5) -> D220
SLN(1000, 0, -5) -> D-200
Replace("abab", "b", "x", 1, -2) -> E5
Replace("abab", "b", "x", 1, -3) -> E5
Replace("abab", "b", "x", 1, 1.5) -> 'axax'
InStrRev("abab", "b", -1) -> L4
InStrRev("abab", "b", -2) -> E5
InStrRev("", "b", 0) -> E5
InStrRev("", "", 0) -> E5
InStrRev("", "b", 5) -> L0
InStrRev("ab", "", -2) -> E5
Split("a,b", ",", -2) -> E5
Split("a,b", ",", 0) -> String()[]0--1
Split("a,b", vn) -> E94
Split("", vn) -> E94
Split(vn, vn) -> E94
Split("a,b", ve) -> String()['a,b']0-0
Left("abc", o) -> E5
Left("abc", vn) -> E94
Mid("abc", 1, o) -> E5
String(vn, "a") -> E94
String(2, vn) -> Null
Space(vn) -> E94
Space(ve) -> ''
String(2, ve) -> '{0}{0}'
Sin(9.2233720368547748E+18) -> E5
Sin(9.2233720368547758E+18) -> E5
Cos(-9.2233720368547758E+18) -> E5
Tan(9.2233720368547758E+18) -> E5
Atn(1E+300) -> D1.5707963267949
Sin(1E+18) -> D-.992816104053003
Partition(1, 0, 10, vn) -> Null
Partition(1, 0, vn, 5) -> Null
Partition(1, vn, 10, 5) -> Null
Partition("x", 0, vn, 5) -> Null
MonthName(1, "True") -> 'Jan'
MonthName(1, "x") -> E13
MonthName(vn, -1) -> E94
MonthName("x", vn) -> E94
WeekdayName(1, "x", vn) -> E94
WeekdayName(vn, True, -1) -> E94
WeekdayName(8, True, 9) -> E5
Weekday(dt, 9) -> E5
Weekday(vn, 9) -> Null
Weekday("x", 9) -> E13
DatePart("x", vn) -> Null
DatePart(vn, vn) -> E94
DatePart("d", vn, 9) -> Null
DatePart("d", dt, 9) -> I22
DatePart("d", "x", 9) -> E13
DateDiff("x", vn, dt) -> Null
DateDiff("d", vn, "x") -> Null
DateDiff("d", "x", vn) -> Null
DateDiff("d", dt, vn, 9) -> Null
DateDiff("d", dt, dt, 9) -> L0
DateAdd("x", 1, vn) -> Null
DateAdd(vn, 1, vn) -> E94
DateAdd("x", 1, "x") -> E13
DateAdd("d", "x", vn) -> E13
DateAdd("yyyy", -1, DateSerial(100, 1, 1)) -> E5
DateAdd("m", -1, DateSerial(100, 1, 31)) -> E5
DateAdd("d", -1, DateSerial(100, 1, 1)) -> E5
DateAdd("d", -0.5, DateSerial(100, 1, 1)) -> T-657434
DateSerial(99, 12, 31) -> T36525
DateSerial(100, 1, 0) -> E5
DateSerial(100, 0, 1) -> T36495
DateSerial(9999, 12, 32) -> E5
DateAdd("yyyy", 7974, dt) -> E5
DateAdd("yyyy", 10000, dt) -> E5
DateAdd("yyyy", 2147483647, dt) -> T46013
DateAdd("m", -2147483647, dt) -> E5
Hex(d) -> E6
Oct(vd) -> E6
Hex(-1.5) -> 'FFFFFFFE'
Hex(True) -> 'FFFF'
Hex(b) -> 'C8'
Hex(vt) -> 'B52A'
Hex(-32768) -> 'FFFF8000'
Hex(-32769) -> 'FFFF7FFF'
Hex(65535) -> 'FFFF'
Hex(1.5) -> '2'
Hex(40000#) -> '9C40'
Error(True) -> 'Application-defined{32}or{32}object-defined{32}error'
Error(-5) -> 'Application-defined{32}or{32}object-defined{32}error'
Error(70000) -> E6
Error(32768) -> 'Application-defined{32}or{32}object-defined{32}error'
Error(65535) -> 'Application-defined{32}or{32}object-defined{32}error'
Error(65536) -> E6
CVErr(65535) -> ErrError 65535
CVErr(65536) -> E5
QBColor(True) -> E5
RGB(True, 0, 0) -> E5
b = True: b -> Y255
b = o: b -> Y255
b = vo: b -> Y255
b = ve: b -> Y0
b = vt: b -> E6
b = "True": b -> E13
c = dt: c -> C46378
c = vt: c -> C46378
c = o: c -> C-1
c = ve: c -> C0
c = CDate(-1.25): c -> C-1.25
c = "True": c -> E13
i = o: i -> I-1
i = vo: i -> I-1
i = vs: i -> E13
i = ve: i -> I0
i = CDate(12): i -> I12
i = vm: i -> I2
g = vt: g -> L46378
g = dt: g -> L46378
g = vs: g -> E13
g = o: g -> L-1
d = vt: d -> D46378
d = dt: d -> D46378
d = vs: d -> E13
d = ve: d -> D0
f = vt: f -> S46378
f = vo: f -> S-1
dt = 3000000#: dt -> E6
dt = d: dt -> E6
dt = vd: dt -> E13
dt = o: dt -> T-1
dt = vo: dt -> T-1
dt = ve: dt -> T0
dt = vs: dt -> E13
dt = c: dt -> T2.5
dt = vm: dt -> T1.5
dt = i: dt -> T7
s = vt: s -> '22/12/2026'
s = vo: s -> 'True'
s = ve: s -> ''
s = vm: s -> '1.5'
s = CVErr(3): s -> E13
s = Array(1): s -> E13
s = vn: s -> E94
o = vt: o -> True
o = ve: o -> False
o = vs: o -> True
o = "x": o -> E13
o = vm: o -> True
o = CVErr(3): o -> E13
r = Format(ve): TypeName(ve) -> 'Null'
r = Format(ve, "0"): TypeName(ve) -> 'Null'
r = Format(ve, "0;0;0;n"): TypeName(ve) -> 'Null'
r = FormatDateTime(ve): TypeName(ve) -> 'Empty'
r = FormatNumber(ve): TypeName(ve) -> 'Empty'
r = CStr(ve): TypeName(ve) -> 'Empty'
r = Format$(ve): TypeName(ve) -> 'Null'
r = Format((ve)): TypeName(ve) -> 'Empty'
r = Round(ve): TypeName(ve) -> 'Empty'
```

#### Strings as Booleans, and years below 100

```text
o \ "0" -> E11
o Mod "0" -> E11
o \ "1" -> True
o Mod "1" -> False
o \ "2" -> True
o Mod "2" -> False
o \ "-1" -> True
o Mod "-1" -> False
o \ "0.4" -> True
o Mod "0.4" -> False
o \ "0.5" -> True
o Mod "0.5" -> False
o \ "True" -> True
o Mod "True" -> False
o \ "False" -> E11
o Mod "False" -> E11
o \ "x" -> E13
o Mod "x" -> E13
o \ "" -> E13
o Mod "" -> E13
o \ " 3 " -> True
o Mod " 3 " -> False
o \ "1E10" -> True
o Mod "1E10" -> False
o \ "&H10" -> True
o Mod "&H10" -> False
o \ CStr(7) -> True
o Mod CStr(7) -> False
(Not o) \ "0" -> E11
(Not o) Mod "0" -> E11
(Not o) \ "1" -> False
(Not o) Mod "1" -> False
(Not o) \ "2" -> False
(Not o) Mod "2" -> False
(Not o) \ "-1" -> False
(Not o) Mod "-1" -> False
(Not o) \ "0.4" -> False
(Not o) Mod "0.4" -> False
(Not o) \ "0.5" -> False
(Not o) Mod "0.5" -> False
(Not o) \ "True" -> False
(Not o) Mod "True" -> False
(Not o) \ "False" -> E11
(Not o) Mod "False" -> E11
(Not o) \ "x" -> E13
(Not o) Mod "x" -> E13
(Not o) \ "" -> E13
(Not o) Mod "" -> E13
(Not o) \ " 3 " -> False
(Not o) Mod " 3 " -> False
(Not o) \ "1E10" -> False
(Not o) Mod "1E10" -> False
(Not o) \ "&H10" -> False
(Not o) Mod "&H10" -> False
(Not o) \ CStr(7) -> False
(Not o) Mod CStr(7) -> False
"6" \ o -> L-6
"6" Mod o -> L0
"0" \ o -> L0
"x" \ o -> E13
"6" \ (Not o) -> E11
"True" \ o -> E13
"True" Mod o -> E13
i \ "3" -> L2
o ^ "2" -> D1
o - "2" -> D-3
"6" / o -> D-6
DateSerial(0, 1, 1) -> T36526
DateSerial(0, 0, 1) -> T36495
DateSerial(0, 13, 1) -> T36892
DateSerial(0, -12, 1) -> T36130
DateSerial(0, 1, 0) -> T36525
DateSerial(0, 12, 32) -> T36892
DateSerial(0, 1, -400) -> T36125
DateSerial(1, 1, 1) -> T36892
DateSerial(1, 0, 1) -> T36861
DateSerial(1, 13, 1) -> T37257
DateSerial(1, -12, 1) -> T36495
DateSerial(1, 1, 0) -> T36891
DateSerial(1, 12, 32) -> T37257
DateSerial(1, 1, -400) -> T36491
DateSerial(29, 1, 1) -> T47119
DateSerial(29, 0, 1) -> T47088
DateSerial(29, 13, 1) -> T47484
DateSerial(29, -12, 1) -> T46722
DateSerial(29, 1, 0) -> T47118
DateSerial(29, 12, 32) -> T47484
DateSerial(29, 1, -400) -> T46718
DateSerial(30, 1, 1) -> T47484
DateSerial(30, 0, 1) -> T47453
DateSerial(30, 13, 1) -> T47849
DateSerial(30, -12, 1) -> T47088
DateSerial(30, 1, 0) -> T47483
DateSerial(30, 12, 32) -> T47849
DateSerial(30, 1, -400) -> T47083
DateSerial(49, 1, 1) -> T54424
DateSerial(49, 0, 1) -> T54393
DateSerial(49, 13, 1) -> T18264
DateSerial(49, -12, 1) -> T54027
DateSerial(49, 1, 0) -> T54423
DateSerial(49, 12, 32) -> T54789
DateSerial(49, 1, -400) -> T54023
DateSerial(50, 1, 1) -> T18264
DateSerial(50, 0, 1) -> T54758
DateSerial(50, 13, 1) -> T18629
DateSerial(50, -12, 1) -> T54393
DateSerial(50, 1, 0) -> T18263
DateSerial(50, 12, 32) -> T18629
DateSerial(50, 1, -400) -> T17863
DateSerial(99, 1, 1) -> T36161
DateSerial(99, 0, 1) -> T36130
DateSerial(99, 13, 1) -> T-657434
DateSerial(99, -12, 1) -> T35765
DateSerial(99, 1, 0) -> T36160
DateSerial(99, 12, 32) -> T36526
DateSerial(99, 1, -400) -> T35760
DateSerial(100, 1, 1) -> T-657434
DateSerial(100, 13, 1) -> T-657069
DateSerial(100, -12, 1) -> T36130
DateSerial(100, 12, 32) -> T-657069
DateSerial(100, 1, -400) -> E5
DateSerial(101, 1, 1) -> T-657069
DateSerial(101, 0, 1) -> T-657100
DateSerial(101, 13, 1) -> T-656704
DateSerial(101, -12, 1) -> T36495
DateSerial(101, 1, 0) -> T-657070
DateSerial(101, 12, 32) -> T-656704
DateSerial(101, 1, -400) -> E5
DateSerial(-1, 1, 1) -> T36161
DateSerial(-1, 0, 1) -> T36130
DateSerial(-1, 13, 1) -> T36526
DateSerial(-1, -12, 1) -> T35765
DateSerial(-1, 1, 0) -> T36160
DateSerial(-1, 12, 32) -> T36526
DateSerial(-1, 1, -400) -> T35760
DateSerial(-2, 1, 1) -> T35796
DateSerial(-2, 0, 1) -> T35765
DateSerial(-2, 13, 1) -> T36161
DateSerial(-2, -12, 1) -> T35400
DateSerial(-2, 1, 0) -> T35795
DateSerial(-2, 12, 32) -> T36161
DateSerial(-2, 1, -400) -> T35395
DateSerial(-50, 1, 1) -> T18264
DateSerial(-50, 0, 1) -> T18233
DateSerial(-50, 13, 1) -> T18629
DateSerial(-50, -12, 1) -> T17868
DateSerial(-50, 1, 0) -> T18263
DateSerial(-50, 12, 32) -> T18629
DateSerial(-50, 1, -400) -> T17863
DateSerial(-100, 1, 1) -> T2
DateSerial(-100, 0, 1) -> T-29
DateSerial(-100, 13, 1) -> T367
DateSerial(-100, -12, 1) -> T-394
DateSerial(-100, 1, 0) -> T1
DateSerial(-100, 12, 32) -> T367
DateSerial(-100, 1, -400) -> T-399
DateSerial(-101, 1, 1) -> T-363
DateSerial(-101, 0, 1) -> T-394
DateSerial(-101, 13, 1) -> T2
DateSerial(-101, -12, 1) -> T-759
DateSerial(-101, 1, 0) -> T-364
DateSerial(-101, 12, 32) -> T2
DateSerial(-101, 1, -400) -> T-764
DateSerial(-1799, 1, 1) -> T-620545
DateSerial(-1799, 0, 1) -> T-620576
DateSerial(-1799, 13, 1) -> T-620180
DateSerial(-1799, -12, 1) -> T-620941
DateSerial(-1799, 1, 0) -> T-620546
DateSerial(-1799, 12, 32) -> T-620180
DateSerial(-1799, 1, -400) -> T-620946
DateSerial(-1800, 1, 1) -> T-620910
DateSerial(-1800, 0, 1) -> T-620941
DateSerial(-1800, 13, 1) -> T-620545
DateSerial(-1800, -12, 1) -> T-621306
DateSerial(-1800, 1, 0) -> T-620911
DateSerial(-1800, 12, 32) -> T-620545
DateSerial(-1800, 1, -400) -> T-621311
DateSerial(-1899, 1, 1) -> T-657069
DateSerial(-1899, 0, 1) -> T-657100
DateSerial(-1899, 13, 1) -> T-656704
DateSerial(-1899, -12, 1) -> E5
DateSerial(-1899, 1, 0) -> T-657070
DateSerial(-1899, 12, 32) -> T-656704
DateSerial(-1899, 1, -400) -> E5
DateSerial(-1900, 1, 1) -> T-657434
DateSerial(-1900, 0, 1) -> E5
DateSerial(-1900, 13, 1) -> T-657069
DateSerial(-1900, -12, 1) -> E5
DateSerial(-1900, 1, 0) -> E5
DateSerial(-1900, 12, 32) -> T-657069
DateSerial(-1900, 1, -400) -> E5
DateSerial(-1901, 1, 1) -> E5
DateSerial(-1901, 0, 1) -> E5
DateSerial(-1901, 13, 1) -> T-657434
DateSerial(-1901, -12, 1) -> E5
DateSerial(-1901, 1, 0) -> E5
DateSerial(-1901, 12, 32) -> T-657434
DateSerial(-1901, 1, -400) -> E5
DateSerial(-2000, 1, 1) -> E5
DateSerial(-2000, 0, 1) -> E5
DateSerial(-2000, 13, 1) -> E5
DateSerial(-2000, -12, 1) -> E5
DateSerial(-2000, 1, 0) -> E5
DateSerial(-2000, 12, 32) -> E5
DateSerial(-2000, 1, -400) -> E5
DateSerial(-32768, 1, 1) -> E5
DateSerial(-32768, 0, 1) -> E5
DateSerial(-32768, 13, 1) -> E5
DateSerial(-32768, -12, 1) -> E5
DateSerial(-32768, 1, 0) -> E5
DateSerial(-32768, 12, 32) -> E5
DateSerial(-32768, 1, -400) -> E5
DateSerial(100, -841, 1) -> T47423
DateSerial(150, -601, 1) -> T36465
DateSerial(150, -600, 1) -> T36495
DateSerial(149, -600, 1) -> T36130
DateSerial(0, 1201, 1) -> T-657434
DateSerial(0, 1200, 1) -> T36495
DateSerial(0, 1212, 1) -> T-657100
DateSerial(0, 1, 32767) -> T69292
DateSerial(1899, 12, 30) -> T0
DateSerial(1, 32767, 1) -> T303699
DateSerial(1, -32768, 1) -> T303730
DateSerial(1900, -32768, -32768) -> T964557
TimeSerial(0, 0, -1) -> T-1.15740740740741E-05
CDbl(TimeSerial(0, 0, -1)) -> D-1.15740740740741E-05
CStr(TimeSerial(0, 0, -1)) -> '00:00:01'
Hour(TimeSerial(0, 0, -1)) -> I0
Second(TimeSerial(0, 0, -1)) -> I1
TimeSerial(0, 0, 0) -> T0
CDbl(TimeSerial(0, 0, 0)) -> D0
CStr(TimeSerial(0, 0, 0)) -> '00:00:00'
Hour(TimeSerial(0, 0, 0)) -> I0
Second(TimeSerial(0, 0, 0)) -> I0
TimeSerial(-24, 0, 0) -> T-1
CDbl(TimeSerial(-24, 0, 0)) -> D-1
CStr(TimeSerial(-24, 0, 0)) -> '29/12/1899'
Hour(TimeSerial(-24, 0, 0)) -> I0
Second(TimeSerial(-24, 0, 0)) -> I0
TimeSerial(-24, 0, -1) -> T-1.00001157407407
CDbl(TimeSerial(-24, 0, -1)) -> D-1.00001157407407
CStr(TimeSerial(-24, 0, -1)) -> '29/12/1899{32}00:00:01'
Hour(TimeSerial(-24, 0, -1)) -> I0
Second(TimeSerial(-24, 0, -1)) -> I1
TimeSerial(-25, 0, 0) -> T-1.04166666666667
CDbl(TimeSerial(-25, 0, 0)) -> D-1.04166666666667
CStr(TimeSerial(-25, 0, 0)) -> '29/12/1899{32}01:00:00'
Hour(TimeSerial(-25, 0, 0)) -> I1
Second(TimeSerial(-25, 0, 0)) -> I0
TimeSerial(-47, -59, -59) -> T-1.99998842592593
CDbl(TimeSerial(-47, -59, -59)) -> D-1.99998842592593
CStr(TimeSerial(-47, -59, -59)) -> '29/12/1899{32}23:59:59'
Hour(TimeSerial(-47, -59, -59)) -> I23
Second(TimeSerial(-47, -59, -59)) -> I59
TimeSerial(-48, 0, 0) -> T-2
CDbl(TimeSerial(-48, 0, 0)) -> D-2
CStr(TimeSerial(-48, 0, 0)) -> '28/12/1899'
Hour(TimeSerial(-48, 0, 0)) -> I0
Second(TimeSerial(-48, 0, 0)) -> I0
TimeSerial(-48, 0, -1) -> T-2.00001157407407
CDbl(TimeSerial(-48, 0, -1)) -> D-2.00001157407407
CStr(TimeSerial(-48, 0, -1)) -> '28/12/1899{32}00:00:01'
Hour(TimeSerial(-48, 0, -1)) -> I0
Second(TimeSerial(-48, 0, -1)) -> I1
TimeSerial(-49, 0, 0) -> T-2.04166666666667
CDbl(TimeSerial(-49, 0, 0)) -> D-2.04166666666667
CStr(TimeSerial(-49, 0, 0)) -> '28/12/1899{32}01:00:00'
Hour(TimeSerial(-49, 0, 0)) -> I1
Second(TimeSerial(-49, 0, 0)) -> I0
TimeSerial(-1, 60, 0) -> T0
CDbl(TimeSerial(-1, 60, 0)) -> D0
CStr(TimeSerial(-1, 60, 0)) -> '00:00:00'
Hour(TimeSerial(-1, 60, 0)) -> I0
Second(TimeSerial(-1, 60, 0)) -> I0
TimeSerial(-1, 59, 0) -> T-6.94444444444444E-04
CDbl(TimeSerial(-1, 59, 0)) -> D-6.94444444444444E-04
CStr(TimeSerial(-1, 59, 0)) -> '00:01:00'
Hour(TimeSerial(-1, 59, 0)) -> I0
Second(TimeSerial(-1, 59, 0)) -> I0
TimeSerial(24, 0, 0) -> T1
CDbl(TimeSerial(24, 0, 0)) -> D1
CStr(TimeSerial(24, 0, 0)) -> '31/12/1899'
Hour(TimeSerial(24, 0, 0)) -> I0
Second(TimeSerial(24, 0, 0)) -> I0
TimeSerial(25, 0, 0) -> T1.04166666666667
CDbl(TimeSerial(25, 0, 0)) -> D1.04166666666667
CStr(TimeSerial(25, 0, 0)) -> '31/12/1899{32}01:00:00'
Hour(TimeSerial(25, 0, 0)) -> I1
Second(TimeSerial(25, 0, 0)) -> I0
TimeSerial(-32768, 0, 0) -> T-1365.33333333333
CDbl(TimeSerial(-32768, 0, 0)) -> D-1365.33333333333
CStr(TimeSerial(-32768, 0, 0)) -> '04/04/1896{32}08:00:00'
Hour(TimeSerial(-32768, 0, 0)) -> I8
Second(TimeSerial(-32768, 0, 0)) -> I0
TimeSerial(-32768, -32768, -32768) -> T-1388.46814814815
CDbl(TimeSerial(-32768, -32768, -32768)) -> D-1388.46814814815
CStr(TimeSerial(-32768, -32768, -32768)) -> '12/03/1896{32}11:14:08'
Hour(TimeSerial(-32768, -32768, -32768)) -> I11
Second(TimeSerial(-32768, -32768, -32768)) -> I8
TimeSerial(32767, 32767, 32767) -> T1388.42577546296
CDbl(TimeSerial(32767, 32767, 32767)) -> D1388.42577546296
CStr(TimeSerial(32767, 32767, 32767)) -> '19/10/1903{32}10:13:07'
Hour(TimeSerial(32767, 32767, 32767)) -> I10
Second(TimeSerial(32767, 32767, 32767)) -> I7
TimeSerial(24, 0, -1) -> T.999988425925926
CDbl(TimeSerial(24, 0, -1)) -> D.999988425925926
CStr(TimeSerial(24, 0, -1)) -> '23:59:59'
Hour(TimeSerial(24, 0, -1)) -> I23
Second(TimeSerial(24, 0, -1)) -> I59
TimeSerial(0, -1440, 0) -> T-1
CDbl(TimeSerial(0, -1440, 0)) -> D-1
CStr(TimeSerial(0, -1440, 0)) -> '29/12/1899'
Hour(TimeSerial(0, -1440, 0)) -> I0
Second(TimeSerial(0, -1440, 0)) -> I0
TimeSerial(0, -1441, 0) -> T-1.00069444444444
CDbl(TimeSerial(0, -1441, 0)) -> D-1.00069444444444
CStr(TimeSerial(0, -1441, 0)) -> '29/12/1899{32}00:01:00'
Hour(TimeSerial(0, -1441, 0)) -> I0
Second(TimeSerial(0, -1441, 0)) -> I0
TimeSerial(0, 0, -32768) -> T-.379259259259259
CDbl(TimeSerial(0, 0, -32768)) -> D-.379259259259259
CStr(TimeSerial(0, 0, -32768)) -> '09:06:08'
Hour(TimeSerial(0, 0, -32768)) -> I9
Second(TimeSerial(0, 0, -32768)) -> I8
TimeSerial(-12, 0, 0) -> T-.5
CDbl(TimeSerial(-12, 0, 0)) -> D-.5
CStr(TimeSerial(-12, 0, 0)) -> '12:00:00'
Hour(TimeSerial(-12, 0, 0)) -> I12
Second(TimeSerial(-12, 0, 0)) -> I0
TimeSerial(-23, -59, -59) -> T-.999988425925926
CDbl(TimeSerial(-23, -59, -59)) -> D-.999988425925926
CStr(TimeSerial(-23, -59, -59)) -> '23:59:59'
Hour(TimeSerial(-23, -59, -59)) -> I23
Second(TimeSerial(-23, -59, -59)) -> I59
DateDiff("s", -0.5, 0) -> L-43199
DateDiff("n", -0.5, 0) -> L-719
DateDiff("h", -0.5, 0) -> L-11
DateDiff("d", -0.5, 0) -> L0
DateDiff("s", 0, -0.5) -> L43199
Hour(-0.5) -> I12
Minute(-0.5) -> I0
Second(-0.5) -> I0
DateAdd("s", 1, -0.5) -> T.500011574074074
CStr(CDate(-0.5)) -> '12:00:00'
DateDiff("s", -0.25, 0) -> L-21599
DateDiff("n", -0.25, 0) -> L-359
DateDiff("h", -0.25, 0) -> L-5
DateDiff("d", -0.25, 0) -> L0
DateDiff("s", 0, -0.25) -> L21599
Hour(-0.25) -> I6
Minute(-0.25) -> I0
Second(-0.25) -> I0
DateAdd("s", 1, -0.25) -> T.250011574074074
CStr(CDate(-0.25)) -> '06:00:00'
DateDiff("s", -0.75, 0) -> L-64799
DateDiff("n", -0.75, 0) -> L-1079
DateDiff("h", -0.75, 0) -> L-17
DateDiff("d", -0.75, 0) -> L0
DateDiff("s", 0, -0.75) -> L64799
Hour(-0.75) -> I18
Minute(-0.75) -> I0
Second(-0.75) -> I0
DateAdd("s", 1, -0.75) -> T.750011574074074
CStr(CDate(-0.75)) -> '18:00:00'
DateDiff("s", -0.1, 0) -> L-8639
DateDiff("n", -0.1, 0) -> L-143
DateDiff("h", -0.1, 0) -> L-2
DateDiff("d", -0.1, 0) -> L0
DateDiff("s", 0, -0.1) -> L8639
Hour(-0.1) -> I2
Minute(-0.1) -> I24
Second(-0.1) -> I0
DateAdd("s", 1, -0.1) -> T.100011574074074
CStr(CDate(-0.1)) -> '02:24:00'
DateDiff("s", -0.9, 0) -> L-77759
DateDiff("n", -0.9, 0) -> L-1295
DateDiff("h", -0.9, 0) -> L-21
DateDiff("d", -0.9, 0) -> L0
DateDiff("s", 0, -0.9) -> L77759
Hour(-0.9) -> I21
Minute(-0.9) -> I36
Second(-0.9) -> I0
DateAdd("s", 1, -0.9) -> T.900011574074074
CStr(CDate(-0.9)) -> '21:36:00'
DateDiff("s", -0.999999, 0) -> L-86399
DateDiff("n", -0.999999, 0) -> L-1439
DateDiff("h", -0.999999, 0) -> L-23
DateDiff("d", -0.999999, 0) -> L1
DateDiff("s", 0, -0.999999) -> L86399
Hour(-0.999999) -> I0
Minute(-0.999999) -> I0
Second(-0.999999) -> I0
DateAdd("s", 1, -0.999999) -> T1.00001057407407
CStr(CDate(-0.999999)) -> '31/12/1899'
DateDiff("s", -0.00001, 0) -> L0
DateDiff("n", -0.00001, 0) -> L0
DateDiff("h", -0.00001, 0) -> L0
DateDiff("d", -0.00001, 0) -> L0
DateDiff("s", 0, -0.00001) -> L0
Hour(-0.00001) -> I0
Minute(-0.00001) -> I0
Second(-0.00001) -> I1
DateAdd("s", 1, -0.00001) -> T2.15740740740741E-05
CStr(CDate(-0.00001)) -> '00:00:01'
DateDiff("s", -1.5, 0) -> L43200
DateDiff("n", -1.5, 0) -> L720
DateDiff("h", -1.5, 0) -> L12
DateDiff("d", -1.5, 0) -> L1
DateDiff("s", 0, -1.5) -> L-43200
Hour(-1.5) -> I12
Minute(-1.5) -> I0
Second(-1.5) -> I0
DateAdd("s", 1, -1.5) -> T-1.50001157407407
CStr(CDate(-1.5)) -> '29/12/1899{32}12:00:00'
DateDiff("s", -1.75, 0) -> L21600
DateDiff("n", -1.75, 0) -> L360
DateDiff("h", -1.75, 0) -> L6
DateDiff("d", -1.75, 0) -> L1
DateDiff("s", 0, -1.75) -> L-21600
Hour(-1.75) -> I18
Minute(-1.75) -> I0
Second(-1.75) -> I0
DateAdd("s", 1, -1.75) -> T-1.75001157407407
CStr(CDate(-1.75)) -> '29/12/1899{32}18:00:00'
DateDiff("s", -2.5, 0) -> L129600
DateDiff("n", -2.5, 0) -> L2160
DateDiff("h", -2.5, 0) -> L36
DateDiff("d", -2.5, 0) -> L2
DateDiff("s", 0, -2.5) -> L-129600
Hour(-2.5) -> I12
Minute(-2.5) -> I0
Second(-2.5) -> I0
DateAdd("s", 1, -2.5) -> T-2.50001157407407
CStr(CDate(-2.5)) -> '28/12/1899{32}12:00:00'
DateDiff("s", 0.5, 0) -> L-43200
DateDiff("n", 0.5, 0) -> L-720
DateDiff("h", 0.5, 0) -> L-12
DateDiff("d", 0.5, 0) -> L0
DateDiff("s", 0, 0.5) -> L43200
Hour(0.5) -> I12
Minute(0.5) -> I0
Second(0.5) -> I0
DateAdd("s", 1, 0.5) -> T.500011574074074
CStr(CDate(0.5)) -> '12:00:00'
DateDiff("s", 0.25, 0) -> L-21600
DateDiff("n", 0.25, 0) -> L-360
DateDiff("h", 0.25, 0) -> L-6
DateDiff("d", 0.25, 0) -> L0
DateDiff("s", 0, 0.25) -> L21600
Hour(0.25) -> I6
Minute(0.25) -> I0
Second(0.25) -> I0
DateAdd("s", 1, 0.25) -> T.250011574074074
CStr(CDate(0.25)) -> '06:00:00'
DateDiff("s", 1.5, 0) -> L-129600
DateDiff("n", 1.5, 0) -> L-2160
DateDiff("h", 1.5, 0) -> L-36
DateDiff("d", 1.5, 0) -> L-1
DateDiff("s", 0, 1.5) -> L129600
Hour(1.5) -> I12
Minute(1.5) -> I0
Second(1.5) -> I0
DateAdd("s", 1, 1.5) -> T1.50001157407407
CStr(CDate(1.5)) -> '31/12/1899{32}12:00:00'
DateAdd("yyyy", 32767, dt) -> E5
DateAdd("m", 32767, dt) -> T1043702
DateAdd("q", 32767, dt) -> E5
DateAdd("yyyy", 32768, dt) -> E5
DateAdd("m", 32768, dt) -> T1043733
DateAdd("q", 32768, dt) -> E5
DateAdd("yyyy", -32768, dt) -> E5
DateAdd("m", -32768, dt) -> E5
DateAdd("q", -32768, dt) -> E5
DateAdd("yyyy", -32769, dt) -> E5
DateAdd("m", -32769, dt) -> E5
DateAdd("q", -32769, dt) -> E5
DateAdd("yyyy", 65535, dt) -> T46013
DateAdd("m", 65535, dt) -> T2041058
DateAdd("q", 65535, dt) -> E5
DateAdd("yyyy", 65536, dt) -> T46378
DateAdd("m", 65536, dt) -> T2041089
DateAdd("q", 65536, dt) -> E5
DateAdd("yyyy", 65537, dt) -> T46743
DateAdd("m", 65537, dt) -> T2041119
DateAdd("q", 65537, dt) -> E5
DateAdd("yyyy", 131072, dt) -> T46378
DateAdd("m", 131072, dt) -> E5
DateAdd("q", 131072, dt) -> E5
DateAdd("m", 2147483647, dt) -> E5
DateAdd("q", 2147483647, dt) -> E5
DateAdd("yyyy", -2147483648#, dt) -> T46378
DateAdd("m", -2147483648#, dt) -> E5
DateAdd("q", -2147483648#, dt) -> E5
DateAdd("yyyy", 7973, dt) -> T2958456
DateAdd("m", 7973, dt) -> T289050
DateAdd("q", 7973, dt) -> T774397
DateAdd("m", 7974, dt) -> T289081
DateAdd("q", 7974, dt) -> T774489
DateAdd("yyyy", -1926, dt) -> T-657079
DateAdd("m", -1926, dt) -> T-12244
DateAdd("q", -1926, dt) -> T-129487
DateAdd("yyyy", -1927, dt) -> E5
DateAdd("m", -1927, dt) -> T-12275
DateAdd("q", -1927, dt) -> T-129579
DateAdd("m", 95675, dt) -> T2958426
DateAdd("q", 95675, dt) -> E5
DateAdd("m", 95676, dt) -> T2958456
DateAdd("q", 95676, dt) -> E5
DateAdd("m", -23123, dt) -> T-657413
DateAdd("q", -23123, dt) -> E5
DateAdd("m", -23124, dt) -> E5
DateAdd("q", -23124, dt) -> E5
DateAdd("m", 786432, dt) -> T46378
DateAdd("q", 786432, dt) -> T46378
DateAdd("d", 2147483647, dt) -> E5
DateAdd("ww", 2147483647, dt) -> E5
DateAdd("h", 2147483647, dt) -> E5
DateAdd("s", 2147483647, dt) -> T71233.1348032407
DateAdd("d", -2147483648#, dt) -> E5
DateAdd("ww", -2147483648#, dt) -> E5
DateAdd("h", -2147483648#, dt) -> E5
DateAdd("s", -2147483648#, dt) -> T21522.8651851852
DateAdd("d", 2912087, dt) -> T2958465
DateAdd("ww", 2912087, dt) -> E5
DateAdd("h", 2912087, dt) -> T167714.958333333
DateAdd("s", 2912087, dt) -> T46411.7047106481
DateAdd("d", 2912088, dt) -> E5
DateAdd("ww", 2912088, dt) -> E5
DateAdd("h", 2912088, dt) -> T167715
DateAdd("s", 2912088, dt) -> T46411.7047222222
DateAdd("d", -703812, dt) -> T-657434
DateAdd("ww", -703812, dt) -> E5
DateAdd("h", -703812, dt) -> T17052.5
DateAdd("s", -703812, dt) -> T46369.8540277778
DateAdd("d", -703813, dt) -> E5
DateAdd("ww", -703813, dt) -> E5
DateAdd("h", -703813, dt) -> T17052.4583333333
DateAdd("s", -703813, dt) -> T46369.8540162037
Str(o) -> '{32}True'
Str$(o) -> '{32}True'
Len(o) -> I2
LTrim(o) -> 'True'
UCase(o) -> 'TRUE'
Hex(o) -> 'FFFF'
Val(o) -> D0
Trim$(o) -> 'True'
o & 1 -> 'True1'
Abs(o) -> I1
Int(o) -> I-1
Fix(o) -> I-1
Sgn(o) -> I-1
Round(o) -> I-1
-o -> I1
Not o -> False
TypeName(o + o) -> 'Integer'
TypeName(o * o) -> 'Integer'
TypeName(o / o) -> 'Double'
TypeName(o - o) -> 'Integer'
Str(vo) -> 'True'
Str$(vo) -> 'True'
Len(vo) -> L4
LTrim(vo) -> 'True'
UCase(vo) -> 'TRUE'
Hex(vo) -> 'FFFF'
Val(vo) -> D0
Trim$(vo) -> 'True'
vo & 1 -> 'True1'
Abs(vo) -> I1
Int(vo) -> I-1
Fix(vo) -> I-1
Sgn(vo) -> I-1
Round(vo) -> I-1
-vo -> I1
Not vo -> False
TypeName(vo + vo) -> 'Integer'
TypeName(vo * vo) -> 'Integer'
TypeName(vo / vo) -> 'Double'
TypeName(vo - vo) -> 'Integer'
Str(b) -> '{32}200'
Str$(b) -> '{32}200'
Len(b) -> I1
LTrim(b) -> '200'
UCase(b) -> '200'
Val(b) -> D200
Trim$(b) -> '200'
b & 1 -> '2001'
Abs(b) -> Y200
Int(b) -> Y200
Fix(b) -> Y200
Sgn(b) -> I1
Round(b) -> Y200
-b -> I-200
Not b -> Y55
TypeName(b + b) -> E6
TypeName(b * b) -> E6
TypeName(b / b) -> 'Double'
TypeName(b - b) -> 'Byte'
Str(i) -> '{32}7'
Str$(i) -> '{32}7'
Len(i) -> I2
LTrim(i) -> '7'
UCase(i) -> '7'
Hex(i) -> '7'
Val(i) -> D7
Trim$(i) -> '7'
i & 1 -> '71'
Abs(i) -> I7
Int(i) -> I7
Fix(i) -> I7
Sgn(i) -> I1
Round(i) -> I7
-i -> I-7
Not i -> I-8
TypeName(i + i) -> 'Integer'
TypeName(i * i) -> 'Integer'
TypeName(i / i) -> 'Double'
TypeName(i - i) -> 'Integer'
Str(g) -> '{32}100000'
Str$(g) -> '{32}100000'
Len(g) -> I4
LTrim(g) -> '100000'
UCase(g) -> '100000'
Hex(g) -> '186A0'
Val(g) -> D100000
Trim$(g) -> '100000'
g & 1 -> '1000001'
Abs(g) -> L100000
Int(g) -> L100000
Fix(g) -> L100000
Sgn(g) -> I1
Round(g) -> L100000
-g -> L-100000
Not g -> L-100001
TypeName(g + g) -> 'Long'
TypeName(g * g) -> E6
TypeName(g / g) -> 'Double'
TypeName(g - g) -> 'Long'
Str(f) -> '{32}1.5'
Str$(f) -> '{32}1.5'
Len(f) -> I4
LTrim(f) -> '1.5'
UCase(f) -> '1.5'
Hex(f) -> '2'
Val(f) -> D1.5
Trim$(f) -> '1.5'
f & 1 -> '1.51'
Abs(f) -> S1.5
Int(f) -> S1
Fix(f) -> S1
Sgn(f) -> I1
Round(f) -> S2
-f -> S-1.5
Not f -> L-3
TypeName(f + f) -> 'Single'
TypeName(f * f) -> 'Single'
TypeName(f / f) -> 'Single'
TypeName(f - f) -> 'Single'
Str(c) -> '{32}2.5'
Str$(c) -> '{32}2.5'
Len(c) -> I8
LTrim(c) -> '2.5'
UCase(c) -> '2.5'
Hex(c) -> '2'
Val(c) -> D2.5
Trim$(c) -> '2.5'
c & 1 -> '2.51'
Abs(c) -> C2.5
Int(c) -> C2
Fix(c) -> C2
Sgn(c) -> I1
Round(c) -> C2
-c -> C-2.5
Not c -> L-3
TypeName(c + c) -> 'Currency'
TypeName(c * c) -> 'Currency'
TypeName(c / c) -> 'Double'
TypeName(c - c) -> 'Currency'
Str(d) -> '{32}10000000000'
Str$(d) -> '{32}10000000000'
Len(d) -> I8
LTrim(d) -> '10000000000'
UCase(d) -> '10000000000'
Val(d) -> D10000000000
Trim$(d) -> '10000000000'
d & 1 -> '100000000001'
Abs(d) -> D10000000000
Int(d) -> D10000000000
Fix(d) -> D10000000000
Sgn(d) -> I1
Round(d) -> D10000000000
-d -> D-10000000000
Not d -> E6
TypeName(d + d) -> 'Double'
TypeName(d * d) -> 'Double'
TypeName(d / d) -> 'Double'
TypeName(d - d) -> 'Double'
Str$(dt) -> '{32}22/12/2026'
Len(dt) -> I8
LTrim(dt) -> '22/12/2026'
UCase(dt) -> '22/12/2026'
Hex(dt) -> 'B52A'
Trim$(dt) -> '22/12/2026'
dt & 1 -> '22/12/20261'
Fix(dt) -> T46378
Not dt -> L-46379
TypeName(dt + dt) -> 'Date'
TypeName(dt * dt) -> 'Double'
TypeName(dt / dt) -> 'Double'
TypeName(dt - dt) -> 'Double'
Str$(vt) -> '22/12/2026'
Len(vt) -> L10
LTrim(vt) -> '22/12/2026'
UCase(vt) -> '22/12/2026'
Trim$(vt) -> '22/12/2026'
vt & 1 -> '22/12/20261'
Int(vt) -> T46378
Sgn(vt) -> I1
Not vt -> L-46379
TypeName(vt + vt) -> 'Date'
TypeName(vt * vt) -> 'Double'
TypeName(vt / vt) -> 'Double'
TypeName(vt - vt) -> 'Double'
Str(s) -> E13
Str$(s) -> E13
Len(s) -> L4
LTrim(s) -> 'True'
UCase(s) -> 'TRUE'
Hex(s) -> E13
Val(s) -> D0
Trim$(s) -> 'True'
s & 1 -> 'True1'
Abs(s) -> E13
Int(s) -> E13
Fix(s) -> E13
Sgn(s) -> E13
Round(s) -> E13
-s -> E13
Not s -> E13
TypeName(s + s) -> 'String'
TypeName(s * s) -> E13
TypeName(s / s) -> E13
TypeName(s - s) -> E13
Str(vs) -> E13
Str$(vs) -> E13
Len(vs) -> L4
LTrim(vs) -> 'True'
UCase(vs) -> 'TRUE'
Hex(vs) -> E13
Val(vs) -> D0
Trim$(vs) -> 'True'
vs & 1 -> 'True1'
Abs(vs) -> E13
Int(vs) -> E13
Fix(vs) -> E13
Sgn(vs) -> E13
Round(vs) -> E13
-vs -> E13
Not vs -> False
TypeName(vs + vs) -> 'String'
TypeName(vs * vs) -> E13
TypeName(vs / vs) -> E13
TypeName(vs - vs) -> E13
dt - vd -> D-9999953622
dt - d -> E6
vt - d -> D-9999953622
d - vt -> D9999953622
vt + d -> D10000046378
d + vt -> D10000046378
vd + dt -> D10000046378
vd + vt -> D10000046378
vt - vd -> D-9999953622
-dt - d -> E6
3000000 + dt -> T3046378
dt + 3000000 -> E6
3000000 - dt -> T2953622
dt - 3000000 -> E6
dt + g * 100 -> E6
g * 100 + dt -> T10046378
CDbl(3000000# + dt) -> D3046378
TypeName(3000000# + dt) -> 'Date'
CStr(3000000# + dt) -> E5
Year(3000000# + dt) -> E5
Sin(2 ^ 63) -> E5
Cos(2 ^ 63) -> E5
Tan(2 ^ 63) -> E5
Sin(2 ^ 63 - 1024) -> E5
Cos(2 ^ 63 - 1024) -> E5
Tan(2 ^ 63 - 1024) -> E5
Sin(2 ^ 63 - 2048) -> E5
Cos(2 ^ 63 - 2048) -> E5
Tan(2 ^ 63 - 2048) -> E5
Sin(2 ^ 63 - 1025) -> E5
Cos(2 ^ 63 - 1025) -> E5
Tan(2 ^ 63 - 1025) -> E5
Sin(9.223372036854775E+18) -> E5
Cos(9.223372036854775E+18) -> E5
Tan(9.223372036854775E+18) -> E5
Sin(9.22337203685477E+18) -> E5
Cos(9.22337203685477E+18) -> E5
Tan(9.22337203685477E+18) -> E5
Sin(9.2233720368547E+18) -> E5
Cos(9.2233720368547E+18) -> E5
Tan(9.2233720368547E+18) -> E5
Sin(-(2 ^ 63)) -> E5
Cos(-(2 ^ 63)) -> E5
Tan(-(2 ^ 63)) -> E5
Sin(-(2 ^ 63 - 1024)) -> E5
Cos(-(2 ^ 63 - 1024)) -> E5
Tan(-(2 ^ 63 - 1024)) -> E5
Sin(9.2233720368547748E+18 - 2 ^ 63) -> D.158533380043996
Cos(9.2233720368547748E+18 - 2 ^ 63) -> D.987353618219848
Tan(9.2233720368547748E+18 - 2 ^ 63) -> D.160563932838798
Replace("abab", "b", "x", 0) -> E5
Replace("abab", "b", "x", 1, 0) -> 'abab'
Replace("", "b", "x", 1, -2) -> E5
Replace(vn, "b", "x", 1, -2) -> E94
Replace("abab", "", "x", 1, -2) -> E5
Split("", ",", -2) -> E5
Split(vn, ",", -2) -> E94
Split("a,b", vn, -2) -> E5
Split("a,b", "", -2) -> E5
UBound(Split("", ",", 0)) -> L-1
FormatDateTime("x", 40000) -> E5
FormatDateTime(dt, 40000) -> E5
FormatDateTime(dt, 5) -> E5
FormatDateTime(dt, -1) -> E5
FormatDateTime("x", 5) -> E5
FormatDateTime(vn, 5) -> E5
FormatDateTime(vn, vn) -> E94
FormatDateTime(dt, d) -> E6
FormatDateTime("x", "x") -> E13
Round("x", 23) -> E13
Round(1.5, 22) -> D1.5
Round(1.5, 23) -> E5
Round(f, 22) -> S1.5
Round(f, 23) -> E5
Round(dt, 23) -> E5
Round(c, 23) -> C2.5
Round(vm, 23) -> M1.5
Round(vm, 28) -> M1.5
Round(vm, 29) -> M1.5
i = CVErr(3): i -> E13
i = Array(1): i -> E13
i = "": i -> E13
i = vn: i -> E94
i = "True": i -> E13
i = " 7 ": i -> I7
i = vd: i -> E6
g = CVErr(3): g -> E13
g = Array(1): g -> E13
g = "": g -> E13
g = vn: g -> E94
g = ve: g -> L0
g = "True": g -> E13
g = vo: g -> L-1
g = " 7 ": g -> L7
g = vd: g -> E6
b = CVErr(3): b -> E13
b = Array(1): b -> E13
b = "": b -> E13
b = vn: b -> E94
b = " 7 ": b -> Y7
b = vd: b -> E6
c = CVErr(3): c -> E13
c = Array(1): c -> E13
c = "": c -> E13
c = vn: c -> E94
c = vo: c -> C-1
c = " 7 ": c -> C7
c = vd: c -> C10000000000
d = CVErr(3): d -> E13
d = Array(1): d -> E13
d = "": d -> E13
d = vn: d -> E94
d = "True": d -> E13
d = o: d -> D-1
d = vo: d -> D-1
d = " 7 ": d -> D7
d = vd: d -> D10000000000
f = CVErr(3): f -> E13
f = Array(1): f -> E13
f = "": f -> E13
f = vn: f -> E94
f = ve: f -> S0
f = "True": f -> E13
f = o: f -> S-1
f = " 7 ": f -> S7
f = vd: f -> S1E+10
s = "": s -> ''
s = "True": s -> 'True'
s = o: s -> 'True'
s = " 7 ": s -> '{32}7{32}'
s = vd: s -> '10000000000'
o = Array(1): o -> E13
o = "": o -> E13
o = vn: o -> E94
o = "True": o -> True
o = o: o -> True
o = vo: o -> True
o = " 7 ": o -> True
o = vd: o -> True
dt = CVErr(3): dt -> E13
dt = Array(1): dt -> E13
dt = "": dt -> E13
dt = vn: dt -> E94
dt = "True": dt -> E13
dt = " 7 ": dt -> T7
r = Format(ve): r -> ''
r = Format(ve, "0"): r -> ''
r = Format$(ve): r -> ''
r = Format(ve, "@"): TypeName(ve) -> 'Null'
r = Format(ve, "@"): r -> ''
r = Format(ve, "yyyy"): TypeName(ve) -> 'Null'
r = Format(ve, "yyyy"): r -> ''
r = Format(ve, ""): TypeName(ve) -> 'Null'
r = Format(ve, ""): r -> ''
r = FormatNumber(ve): r -> ''
r = FormatDateTime(ve): r -> '00:00:00'
r = FormatCurrency(ve): TypeName(ve) -> 'Empty'
r = FormatCurrency(ve): r -> ''
```

#### Large numbers, and masks on dates

```text
Sin(2 ^ 61) -> D.923872457093912
Cos(2 ^ 61) -> D-.382700513487057
Tan(2 ^ 61) -> D-2.41408732033268
Sin(2 ^ 62) -> D-.707132927452779
Cos(2 ^ 62) -> D-.707080633953486
Tan(2 ^ 62) -> D1.00007395691069
Sin(2 ^ 62 + 1024) -> D-.586094371618597
Cos(2 ^ 62 + 1024) -> D-.810242795436653
Tan(2 ^ 62 + 1024) -> D.723356474034109
Sin(3E+18) -> D.935962753812377
Cos(3E+18) -> D-.352099025099405
Tan(3E+18) -> D-2.65823727727771
Sin(4E+18) -> D.461557764548992
Cos(4E+18) -> D.887110156623481
Tan(4E+18) -> D.520293631070321
Sin(4.6E+18) -> D-.235325724875649
Cos(4.6E+18) -> D-.971916561856907
Tan(4.6E+18) -> D.24212543968388
Sin(5E+18) -> D-.825511745317171
Cos(5E+18) -> D.564384938090483
Tan(5E+18) -> D-1.46267501062338
Sin(6E+18) -> D-.659103146293385
Cos(6E+18) -> D-.752052553048097
Tan(6E+18) -> D.876405702795656
Sin(7E+18) -> D.667788026203482
Cos(7E+18) -> D-.744351497653668
Tan(7E+18) -> D-.897140703429055
Sin(8E+18) -> D.81890516159968
Cos(8E+18) -> D.573928859969074
Tan(8E+18) -> D1.42684088345689
Sin(9E+18) -> D-.471823603312675
Cos(9E+18) -> D.881692966602912
Tan(9E+18) -> D-.535133681660829
Sin(9.2E+18) -> D.457433938875249
Cos(9.2E+18) -> D.889243606423501
Tan(9.2E+18) -> D.514407903043609
Sin(9.22E+18) -> D-.967005550983074
Cos(9.22E+18) -> D.254755302924045
Tan(9.22E+18) -> D-3.79582108746676
Sin(9.223E+18) -> D-.954294061199203
Cos(9.223E+18) -> D.298869277042543
Tan(9.223E+18) -> D-3.1930149215818
Sin(9.2233E+18) -> D.592677410699893
Cos(9.2233E+18) -> D-.805439933729431
Tan(9.2233E+18) -> D-.735843091309884
Sin(9.22337E+18) -> D.440160851634566
Cos(9.22337E+18) -> D.897918941045534
Tan(9.22337E+18) -> D.490201098912162
Sin(9.223372E+18) -> E5
Cos(9.223372E+18) -> E5
Tan(9.223372E+18) -> E5
Sin(9.2233720368E+18) -> E5
Cos(9.2233720368E+18) -> E5
Tan(9.2233720368E+18) -> E5
Sin(9.22337203685E+18) -> E5
Cos(9.22337203685E+18) -> E5
Tan(9.22337203685E+18) -> E5
Sin(9.223372036854E+18) -> E5
Cos(9.223372036854E+18) -> E5
Tan(9.223372036854E+18) -> E5
Sin(2 ^ 63 - 1048576) -> E5
Cos(2 ^ 63 - 1048576) -> E5
Tan(2 ^ 63 - 1048576) -> E5
Sin(2 ^ 63 - 65536) -> E5
Cos(2 ^ 63 - 65536) -> E5
Tan(2 ^ 63 - 65536) -> E5
Sin(2 ^ 63 - 16384) -> E5
Cos(2 ^ 63 - 16384) -> E5
Tan(2 ^ 63 - 16384) -> E5
Sin(2 ^ 63 - 8192) -> E5
Cos(2 ^ 63 - 8192) -> E5
Tan(2 ^ 63 - 8192) -> E5
Sin(2 ^ 63 - 4096) -> E5
Cos(2 ^ 63 - 4096) -> E5
Tan(2 ^ 63 - 4096) -> E5
Str(True) -> 'True'
Str(False) -> 'False'
Str(#1/1/2000#) -> '01/01/2000'
Str(dt + 1) -> '23/12/2026'
Str(vt + 1) -> '23/12/2026'
Str(i = 7) -> 'True'
Str(vi = 7) -> 'True'
Str(Not o) -> 'False'
Str(CBool(1)) -> 'True'
Str(IsNull(vn)) -> 'True'
Str(DateSerial(2026, 1, 1)) -> '01/01/2026'
Str(-dt) -> '06/01/1773'
Str(dt - 1) -> '21/12/2026'
Str(o And o) -> 'True'
Str(vo And vo) -> 'True'
Str(CVar(o)) -> 'True'
Str(CDate(dt)) -> '22/12/2026'
Str(Date > dt) -> 'True'
Str(DateAdd("d", 1, dt)) -> '23/12/2026'
Str(TimeSerial(1, 2, 3)) -> '01:02:03'
Str(IIf(o, dt, dt)) -> '22/12/2026'
Str(o Or False) -> 'True'
TypeName(LenB(i)) -> 'Integer'
LenB(i) -> I2
TypeName(Len(i)) -> 'Integer'
TypeName(LenB(g)) -> 'Integer'
LenB(g) -> I4
TypeName(Len(g)) -> 'Integer'
TypeName(LenB(b)) -> 'Integer'
LenB(b) -> I1
TypeName(Len(b)) -> 'Integer'
TypeName(LenB(c)) -> 'Integer'
LenB(c) -> I8
TypeName(Len(c)) -> 'Integer'
TypeName(LenB(d)) -> 'Integer'
LenB(d) -> I8
TypeName(Len(d)) -> 'Integer'
TypeName(LenB(f)) -> 'Integer'
LenB(f) -> I4
TypeName(Len(f)) -> 'Integer'
TypeName(LenB(o)) -> 'Integer'
LenB(o) -> I2
TypeName(Len(o)) -> 'Integer'
TypeName(LenB(dt)) -> 'Integer'
LenB(dt) -> I8
TypeName(Len(dt)) -> 'Integer'
TypeName(LenB(s)) -> 'Long'
LenB(s) -> L8
TypeName(Len(s)) -> 'Long'
TypeName(LenB(vi)) -> 'Long'
LenB(vi) -> L2
TypeName(Len(vi)) -> 'Long'
TypeName(LenB(vs)) -> 'Long'
LenB(vs) -> L8
TypeName(Len(vs)) -> 'Long'
Format(dt, "ddddd") -> '22/12/2026'
Format(vt, "ddddd") -> '22/12/2026'
Format(0.75, "ddddd") -> '30/12/1899'
Format(dt, "dddddd") -> '22{32}December{32}2026'
Format(vt, "dddddd") -> '22{32}December{32}2026'
Format(0.75, "dddddd") -> '30{32}December{32}1899'
Format(dt, "ddddddd") -> '22{32}December{32}202622'
Format(vt, "ddddddd") -> '22{32}December{32}202622'
Format(0.75, "ddddddd") -> '30{32}December{32}189930'
Format(dt, "ddddd hh") -> '22/12/2026{32}00'
Format(vt, "ddddd hh") -> '22/12/2026{32}00'
Format(0.75, "ddddd hh") -> '30/12/1899{32}18'
Format(dt, "ddd") -> 'Tue'
Format(vt, "ddd") -> 'Tue'
Format(0.75, "ddd") -> 'Sat'
Format(dt, "c") -> '22/12/2026'
Format(vt, "c") -> '22/12/2026'
Format(0.75, "c") -> '18:00:00'
Format(dt, "c c") -> '22/12/2026{32}22/12/2026'
Format(vt, "c c") -> '22/12/2026{32}22/12/2026'
Format(0.75, "c c") -> '18:00:00{32}18:00:00'
Format(dt, "ttttt") -> '00:00:00'
Format(vt, "ttttt") -> '00:00:00'
Format(0.75, "ttttt") -> '18:00:00'
Format(dt, "ttttt d") -> '00:00:00{32}22'
Format(vt, "ttttt d") -> '00:00:00{32}22'
Format(0.75, "ttttt d") -> '18:00:00{32}30'
Format(dt, "dddd ddddd") -> 'Tuesday{32}22/12/2026'
Format(vt, "dddd ddddd") -> 'Tuesday{32}22/12/2026'
Format(0.75, "dddd ddddd") -> 'Saturday{32}30/12/1899'
Format(dt, "yyyyy") -> '2026356'
Format(vt, "yyyyy") -> '2026356'
Format(0.75, "yyyyy") -> '1899364'
Format(dt, "mmmmm") -> 'December12'
Format(vt, "mmmmm") -> 'December12'
Format(0.75, "mmmmm") -> 'December12'
Format(dt, "hhh") -> '000'
Format(vt, "hhh") -> '000'
Format(0.75, "hhh") -> '1818'
Format(dt, "nnn") -> '000'
Format(vt, "nnn") -> '000'
Format(0.75, "nnn") -> '000'
Format(dt, "sss") -> '000'
Format(vt, "sss") -> '000'
Format(0.75, "sss") -> '000'
Format(dt, "www") -> '523'
Format(vt, "www") -> '523'
Format(0.75, "www") -> '527'
Format(dt, "qq") -> '44'
Format(vt, "qq") -> '44'
Format(0.75, "qq") -> '44'
Format(dt, "[h]:nn") -> ':00'
Format(vt, "[h]:nn") -> ':00'
Format(0.75, "[h]:nn") -> ':00'
Format(dt, "[h]") -> '22/12/2026'
Format(vt, "[h]") -> '22/12/2026'
Format(0.75, "[h]") -> '0.75'
Format(dt, "[Red]") -> '22/12/2026'
Format(vt, "[Red]") -> '22/12/2026'
Format(0.75, "[Red]") -> '0.75'
Format(dt, "[Red]d") -> '22'
Format(vt, "[Red]d") -> '22'
Format(0.75, "[Red]d") -> '30'
Format(dt, "*-d") -> '22'
Format(vt, "*-d") -> '22'
Format(0.75, "*-d") -> '30'
Format(dt, "h:nn:ss.0") -> '0:00:00.0'
Format(vt, "h:nn:ss.0") -> '0:00:00.0'
Format(0.75, "h:nn:ss.0") -> '18:00:00.0'
Format(dt, "d/m;x") -> '22/12'
Format(vt, "d/m;x") -> '22/12'
Format(0.75, "d/m;x") -> '30/12'
Format(dt, "x;d") -> 'x'
Format(vt, "x;d") -> 'x'
Format(0.75, "x;d") -> 'x'
Format(dt, "ddddd;x") -> '22/12/2026'
Format(vt, "ddddd;x") -> '22/12/2026'
Format(0.75, "ddddd;x") -> '30/12/1899'
Format(7, "a.0") -> 'a7.0'
Format(-7, "a.0") -> '-a7.0'
Format(0, "a.0") -> 'a.0'
Format(1234.5, "a.0") -> 'a1234.5'
Format(0.05, "a.0") -> 'a.1'
Format(vn, "a.0") -> ''
Format(ve, "a.0") -> ''
Format("x", "a.0") -> 'x'
Format(7, "-.0") -> '-7.0'
Format(-7, "-.0") -> '--7.0'
Format(0, "-.0") -> '-.0'
Format(1234.5, "-.0") -> '-1234.5'
Format(0.05, "-.0") -> '-.1'
Format(vn, "-.0") -> ''
Format(ve, "-.0") -> ''
Format("x", "-.0") -> 'x'
Format(7, ".0a") -> '7.0a'
Format(-7, ".0a") -> '-7.0a'
Format(0, ".0a") -> '.0a'
Format(1234.5, ".0a") -> '1234.5a'
Format(0.05, ".0a") -> '.1a'
Format(vn, ".0a") -> ''
Format(ve, ".0a") -> ''
Format("x", ".0a") -> 'x'
Format(7, ".-0") -> '7.-0'
Format(-7, ".-0") -> '-7.-0'
Format(0, ".-0") -> '.-0'
Format(1234.5, ".-0") -> '1234.-5'
Format(0.05, ".-0") -> '.-1'
Format(vn, ".-0") -> ''
Format(ve, ".-0") -> ''
Format("x", ".-0") -> 'x'
Format(7, "*-0") -> '7'
Format(-7, "*-0") -> '-7'
Format(0, "*-0") -> '0'
Format(1234.5, "*-0") -> '1235'
Format(0.05, "*-0") -> '0'
Format(vn, "*-0") -> ''
Format(ve, "*-0") -> ''
Format("x", "*-0") -> 'x'
Format(7, "* ") -> ''
Format(-7, "* ") -> ''
Format(0, "* ") -> ''
Format(1234.5, "* ") -> ''
Format(0.05, "* ") -> ''
Format(vn, "* ") -> ''
Format(ve, "* ") -> ''
Format("x", "* ") -> 'x'
Format(7, "0*-") -> '7'
Format(-7, "0*-") -> '-7'
Format(0, "0*-") -> '0'
Format(1234.5, "0*-") -> '1235'
Format(0.05, "0*-") -> '0'
Format(vn, "0*-") -> ''
Format(ve, "0*-") -> ''
Format("x", "0*-") -> 'x'
Format(7, "0*") -> '7'
Format(-7, "0*") -> '-7'
Format(0, "0*") -> '0'
Format(1234.5, "0*") -> '1235'
Format(0.05, "0*") -> '0'
Format(vn, "0*") -> ''
Format(ve, "0*") -> ''
Format("x", "0*") -> 'x'
Format(7, "[Red]") -> '7'
Format(-7, "[Red]") -> '-7'
Format(0, "[Red]") -> '0'
Format(1234.5, "[Red]") -> '1234.5'
Format(0.05, "[Red]") -> '0.05'
Format(vn, "[Red]") -> ''
Format(ve, "[Red]") -> ''
Format("x", "[Red]") -> 'x'
Format(7, "[Red]-0") -> '-7'
Format(-7, "[Red]-0") -> '--7'
Format(0, "[Red]-0") -> '-0'
Format(1234.5, "[Red]-0") -> '-1235'
Format(0.05, "[Red]-0") -> '-0'
Format(vn, "[Red]-0") -> ''
Format(ve, "[Red]-0") -> ''
Format("x", "[Red]-0") -> 'x'
Format(7, "0[Red]") -> '7'
Format(-7, "0[Red]") -> '-7'
Format(0, "0[Red]") -> '0'
Format(1234.5, "0[Red]") -> '1235'
Format(0.05, "0[Red]") -> '0'
Format(vn, "0[Red]") -> ''
Format(ve, "0[Red]") -> ''
Format("x", "0[Red]") -> 'x'
Format(7, "0[") -> '7'
Format(-7, "0[") -> '-7'
Format(0, "0[") -> '0'
Format(1234.5, "0[") -> '1235'
Format(0.05, "0[") -> '0'
Format(vn, "0[") -> ''
Format(ve, "0[") -> ''
Format("x", "0[") -> 'x'
Format(7, "[0") -> ''
Format(-7, "[0") -> ''
Format(0, "[0") -> ''
Format(1234.5, "[0") -> ''
Format(0.05, "[0") -> ''
Format(vn, "[0") -> ''
Format(ve, "[0") -> ''
Format("x", "[0") -> 'x'
Format(7, "0]") -> '7]'
Format(-7, "0]") -> '-7]'
Format(0, "0]") -> '0]'
Format(1234.5, "0]") -> '1235]'
Format(0.05, "0]") -> '0]'
Format(vn, "0]") -> ''
Format(ve, "0]") -> ''
Format("x", "0]") -> 'x'
Format(7, "a,.0") -> 'a,7.0'
Format(-7, "a,.0") -> '-a,7.0'
Format(0, "a,.0") -> 'a,.0'
Format(1234.5, "a,.0") -> 'a,1234.5'
Format(0.05, "a,.0") -> 'a,.1'
Format(vn, "a,.0") -> ''
Format(ve, "a,.0") -> ''
Format("x", "a,.0") -> 'x'
Format(7, ",.0") -> ',7.0'
Format(-7, ",.0") -> '-,7.0'
Format(0, ",.0") -> ',.0'
Format(1234.5, ",.0") -> ',1234.5'
Format(0.05, ",.0") -> ',.1'
Format(vn, ",.0") -> ''
Format(ve, ",.0") -> ''
Format("x", ",.0") -> 'x'
Format(7, ".") -> '7.'
Format(-7, ".") -> '-7.'
Format(0, ".") -> '.'
Format(1234.5, ".") -> '1235.'
Format(0.05, ".") -> '.'
Format(vn, ".") -> ''
Format(ve, ".") -> ''
Format("x", ".") -> 'x'
Format(7, "-.") -> '-7.'
Format(-7, "-.") -> '--7.'
Format(0, "-.") -> '-.'
Format(1234.5, "-.") -> '-1235.'
Format(0.05, "-.") -> '-.'
Format(vn, "-.") -> ''
Format(ve, "-.") -> ''
Format("x", "-.") -> 'x'
Format(7, ".-") -> '7.-'
Format(-7, ".-") -> '-7.-'
Format(0, ".-") -> '.-'
Format(1234.5, ".-") -> '1235.-'
Format(0.05, ".-") -> '.-'
Format(vn, ".-") -> ''
Format(ve, ".-") -> ''
Format("x", ".-") -> 'x'
Format(7, "0.") -> '7.'
Format(-7, "0.") -> '-7.'
Format(0, "0.") -> '0.'
Format(1234.5, "0.") -> '1235.'
Format(0.05, "0.") -> '0.'
Format(vn, "0.") -> ''
Format(ve, "0.") -> ''
Format("x", "0.") -> 'x'
Format(7, "$.00") -> '$7.00'
Format(-7, "$.00") -> '-$7.00'
Format(0, "$.00") -> '$.00'
Format(1234.5, "$.00") -> '$1234.50'
Format(0.05, "$.00") -> '$.05'
Format(vn, "$.00") -> ''
Format(ve, "$.00") -> ''
Format("x", "$.00") -> 'x'
Format(7, ".00%") -> '700.00%'
Format(-7, ".00%") -> '-700.00%'
Format(0, ".00%") -> '.00%'
Format(1234.5, ".00%") -> '123450.00%'
Format(0.05, ".00%") -> '5.00%'
Format(vn, ".00%") -> ''
Format(ve, ".00%") -> ''
Format("x", ".00%") -> 'x'
Format(7, "%.0") -> '%7.0'
Format(-7, "%.0") -> '-%7.0'
Format(0, "%.0") -> '%.0'
Format(1234.5, "%.0") -> '%1234.5'
Format(0.05, "%.0") -> '%.1'
Format(vn, "%.0") -> ''
Format(ve, "%.0") -> ''
Format("x", "%.0") -> 'x'
Format(7, ".0E+0") -> '.7E+1'
Format(-7, ".0E+0") -> '-.7E+1'
Format(0, ".0E+0") -> '.0E+0'
Format(1234.5, ".0E+0") -> '.1E+4'
Format(0.05, ".0E+0") -> '.5E-1'
Format(vn, ".0E+0") -> ''
Format(ve, ".0E+0") -> ''
Format("x", ".0E+0") -> 'x'
Format(7, "#.0E+0") -> '7.0E+0'
Format(-7, "#.0E+0") -> '-7.0E+0'
Format(0, "#.0E+0") -> '0.0E+0'
Format(1234.5, "#.0E+0") -> '1.2E+3'
Format(0.05, "#.0E+0") -> '5.0E-2'
Format(vn, "#.0E+0") -> ''
Format(ve, "#.0E+0") -> ''
Format("x", "#.0E+0") -> 'x'
Format(7, "0.E+0") -> '7.E+0'
Format(-7, "0.E+0") -> '-7.E+0'
Format(0, "0.E+0") -> '0.E+0'
Format(1234.5, "0.E+0") -> '1.E+3'
Format(0.05, "0.E+0") -> '5.E-2'
Format(vn, "0.E+0") -> ''
Format(ve, "0.E+0") -> ''
Format("x", "0.E+0") -> 'x'
Format(7, ".E+0") -> '.E+2'
Format(-7, ".E+0") -> '-.E+2'
Format(0, ".E+0") -> '.E+0'
Format(1234.5, ".E+0") -> '0000.E+4'
Format(0.05, ".E+0") -> '.E+0'
Format(vn, ".E+0") -> ''
Format(ve, ".E+0") -> ''
Format("x", ".E+0") -> 'x'
Format(7, "E+0.0") -> 'E+7.0'
Format(-7, "E+0.0") -> '-E+7.0'
Format(0, "E+0.0") -> 'E+0.0'
Format(1234.5, "E+0.0") -> 'E+1234.5'
Format(0.05, "E+0.0") -> 'E+0.1'
Format(vn, "E+0.0") -> ''
Format(ve, "E+0.0") -> ''
Format("x", "E+0.0") -> 'x'
Format(7, "0E+") -> '7E+0'
Format(-7, "0E+") -> '-7E+0'
Format(0, "0E+") -> '0E+0'
Format(1234.5, "0E+") -> '1E+3'
Format(0.05, "0E+") -> '5E-2'
Format(vn, "0E+") -> ''
Format(ve, "0E+") -> ''
Format("x", "0E+") -> 'x'
Format(7, "0E") -> '7'
Format(-7, "0E") -> '-7'
Format(0, "0E") -> '0'
Format(1234.5, "0E") -> '1235'
Format(0.05, "0E") -> '0'
Format(vn, "0E") -> ''
Format(ve, "0E") -> ''
Format("x", "0E") -> 'x'
Format(7, "0E+0E+0") -> '7E+0E+0'
Format(-7, "0E+0E+0") -> '-7E+0E+0'
Format(0, "0E+0E+0") -> '0E+0E+0'
Format(1234.5, "0E+0E+0") -> '1E+3E+2'
Format(0.05, "0E+0E+0") -> '5E-2E+0'
Format(vn, "0E+0E+0") -> ''
Format(ve, "0E+0E+0") -> ''
Format("x", "0E+0E+0") -> 'x'
Format(7, "0E+0.0") -> '7E+0.0'
Format(-7, "0E+0.0") -> '-7E+0.0'
Format(0, "0E+0.0") -> '0E+0.0'
Format(1234.5, "0E+0.0") -> '1E+3.2'
Format(0.05, "0E+0.0") -> '5E-2.0'
Format(vn, "0E+0.0") -> ''
Format(ve, "0E+0.0") -> ''
Format("x", "0E+0.0") -> 'x'
Format(7, "0.0E+0.0") -> '7.0E+0.0'
Format(-7, "0.0E+0.0") -> '-7.0E+0.0'
Format(0, "0.0E+0.0") -> '0.0E+0.0'
Format(1234.5, "0.0E+0.0") -> '1.2E+3.3'
Format(0.05, "0.0E+0.0") -> '5.0E-2.0'
Format(vn, "0.0E+0.0") -> ''
Format(ve, "0.0E+0.0") -> ''
Format("x", "0.0E+0.0") -> 'x'
Format(7, "0E-") -> '7E0'
Format(-7, "0E-") -> '-7E0'
Format(0, "0E-") -> '0E0'
Format(1234.5, "0E-") -> '1E3'
Format(0.05, "0E-") -> '5E-2'
Format(vn, "0E-") -> ''
Format(ve, "0E-") -> ''
Format("x", "0E-") -> 'x'
Format(7, "0E+a") -> '7E+0a'
Format(-7, "0E+a") -> '-7E+0a'
Format(0, "0E+a") -> '0E+0a'
Format(1234.5, "0E+a") -> '1E+3a'
Format(0.05, "0E+a") -> '5E-2a'
Format(vn, "0E+a") -> ''
Format(ve, "0E+a") -> ''
Format("x", "0E+a") -> 'x'
Format(7, "0 E+0") -> '7{32}E+0'
Format(-7, "0 E+0") -> '-7{32}E+0'
Format(0, "0 E+0") -> '0{32}E+0'
Format(1234.5, "0 E+0") -> '1{32}E+3'
Format(0.05, "0 E+0") -> '5{32}E-2'
Format(vn, "0 E+0") -> ''
Format(ve, "0 E+0") -> ''
Format("x", "0 E+0") -> 'x'
Format(7, "0,E+0") -> '7E-3'
Format(-7, "0,E+0") -> '-7E-3'
Format(0, "0,E+0") -> '0E+0'
Format(1234.5, "0,E+0") -> '1E+0'
Format(0.05, "0,E+0") -> '5E-5'
Format(vn, "0,E+0") -> ''
Format(ve, "0,E+0") -> ''
Format("x", "0,E+0") -> 'x'
Format(7, "#,E+0") -> '7E-3'
Format(-7, "#,E+0") -> '-7E-3'
Format(0, "#,E+0") -> '0E+0'
Format(1234.5, "#,E+0") -> '1E+0'
Format(0.05, "#,E+0") -> '5E-5'
Format(vn, "#,E+0") -> ''
Format(ve, "#,E+0") -> ''
Format("x", "#,E+0") -> 'x'
Choose(1.99999999, 11, 22, 33) -> I22
Choose(2.99999999, 11, 22, 33) -> I33
Choose(0.99999999, 11, 22, 33) -> I11
Choose(0.9999999, 11, 22, 33) -> Null
Choose(1E+38, 11, 22, 33) -> Null
Choose(CDbl("1E39"), 11, 22, 33) -> E6
Choose(vn, 11, 22, 33) -> E94
Choose("2.9", 11, 22, 33) -> I22
IIf(CVErr(3), 1, 2) -> E13
Switch(CVErr(3), 1, True, 2) -> E13
Switch(True, 1, CVErr(3), 2) -> I1
Not (CVErr(3)) -> E13
CVErr(3) And 1 -> E13
IIf(vn, 1, 2) -> I2
Switch(vn, 1, True, 2) -> I2
Switch(True, 1, vn, 2) -> I1
Not (vn) -> Null
vn And 1 -> Null
IIf(ve, 1, 2) -> I2
Switch(ve, 1, True, 2) -> I2
Switch(True, 1, ve, 2) -> I1
Not (ve) -> I-1
ve And 1 -> I0
IIf("x", 1, 2) -> E13
Switch("x", 1, True, 2) -> E13
Switch(True, 1, "x", 2) -> I1
vs And 1 -> I1
IIf(Array(1), 1, 2) -> E13
Switch(Array(1), 1, True, 2) -> E13
Switch(True, 1, Array(1), 2) -> I1
Not (Array(1)) -> E13
Array(1) And 1 -> E13
Partition(0, 0, 99, 5) -> '{32}{32}0:{32}{32}4'
Partition(5, 1, 9, 3) -> '{32}4:{32}6'
Partition(11, 10, 99, 5) -> '{32}10:{32}14'
Partition(9, 10, 98, 5) -> '{32}{32}:{32}9'
Partition(100, 11, 99, 5) -> '100:{32}{32}{32}'
Partition(1, 101, 105, 5) -> '{32}{32}{32}:100'
Partition(3, 0, 8, 4) -> '{32}0:{32}3'
Partition(1000, 0, 8, 4) -> '{32}9:{32}{32}'
dt = dt -> True
dt < dt -> False
dt >= dt -> True
dt = vt -> True
dt < vt -> False
dt >= vt -> True
dt = o -> False
dt < o -> False
dt >= o -> True
dt = vo -> False
dt < vo -> False
dt >= vo -> True
dt = i -> False
dt < i -> False
dt >= i -> True
dt = vi -> False
dt < vi -> False
dt >= vi -> True
dt = vn -> Null
dt < vn -> Null
dt >= vn -> Null
dt = ve -> False
dt < ve -> False
dt >= ve -> True
dt = "7" -> False
dt < "7" -> False
dt >= "7" -> True
dt = vs -> False
dt < vs -> True
dt >= vs -> False
dt = s -> E13
dt < s -> E13
dt >= s -> E13
dt = vm -> False
dt < vm -> False
dt >= vm -> True
dt = #1/1/2000# -> False
dt < #1/1/2000# -> False
dt >= #1/1/2000# -> True
dt = True -> False
dt < True -> False
dt >= True -> True
vt = dt -> True
vt < dt -> False
vt >= dt -> True
vt = vt -> True
vt < vt -> False
vt >= vt -> True
vt = o -> False
vt < o -> False
vt >= o -> True
vt = vo -> False
vt < vo -> False
vt >= vo -> True
vt = i -> False
vt < i -> False
vt >= i -> True
vt = vi -> False
vt < vi -> False
vt >= vi -> True
vt = vn -> Null
vt < vn -> Null
vt >= vn -> Null
vt = ve -> False
vt < ve -> False
vt >= ve -> True
vt = "7" -> False
vt < "7" -> True
vt >= "7" -> False
vt = vs -> False
vt < vs -> True
vt >= vs -> False
vt = s -> False
vt < s -> True
vt >= s -> False
vt = vm -> False
vt < vm -> False
vt >= vm -> True
vt = #1/1/2000# -> False
vt < #1/1/2000# -> False
vt >= #1/1/2000# -> True
vt = True -> False
vt < True -> False
vt >= True -> True
o = dt -> False
o < dt -> True
o >= dt -> False
o = vt -> False
o < vt -> True
o >= vt -> False
o = o -> True
o < o -> False
o >= o -> True
o = vo -> True
o < vo -> False
o >= vo -> True
o = i -> False
o < i -> True
o >= i -> False
o = vi -> False
o < vi -> True
o >= vi -> False
o = vn -> Null
o < vn -> Null
o >= vn -> Null
o = ve -> False
o < ve -> True
o >= ve -> False
o = "7" -> True
o < "7" -> False
o >= "7" -> True
o = vs -> True
o < vs -> False
o >= vs -> True
o = s -> True
o < s -> False
o >= s -> True
o = vm -> False
o < vm -> True
o >= vm -> False
o = #1/1/2000# -> False
o < #1/1/2000# -> True
o >= #1/1/2000# -> False
o = True -> True
o < True -> False
o >= True -> True
vo = dt -> False
vo < dt -> True
vo >= dt -> False
vo = vt -> False
vo < vt -> True
vo >= vt -> False
vo = o -> True
vo < o -> False
vo >= o -> True
vo = vo -> True
vo < vo -> False
vo >= vo -> True
vo = i -> False
vo < i -> True
vo >= i -> False
vo = vi -> False
vo < vi -> True
vo >= vi -> False
vo = vn -> Null
vo < vn -> Null
vo >= vn -> Null
vo = ve -> False
vo < ve -> True
vo >= ve -> False
vo = "7" -> False
vo < "7" -> False
vo >= "7" -> True
vo = vs -> False
vo < vs -> True
vo >= vs -> False
vo = s -> True
vo < s -> False
vo >= s -> True
vo = vm -> False
vo < vm -> True
vo >= vm -> False
vo = #1/1/2000# -> False
vo < #1/1/2000# -> True
vo >= #1/1/2000# -> False
vo = True -> True
vo < True -> False
vo >= True -> True
i = dt -> False
i < dt -> True
i >= dt -> False
i = vt -> False
i < vt -> True
i >= vt -> False
i = o -> False
i < o -> False
i >= o -> True
i = vo -> False
i < vo -> False
i >= vo -> True
i = i -> True
i < i -> False
i >= i -> True
i = vi -> True
i < vi -> False
i >= vi -> True
i = vn -> Null
i < vn -> Null
i >= vn -> Null
i = ve -> False
i < ve -> False
i >= ve -> True
i = "7" -> True
i < "7" -> False
i >= "7" -> True
i = vs -> False
i < vs -> True
i >= vs -> False
i = s -> E13
i < s -> E13
i >= s -> E13
i = vm -> False
i < vm -> False
i >= vm -> True
i = #1/1/2000# -> False
i < #1/1/2000# -> True
i >= #1/1/2000# -> False
i = True -> False
i < True -> False
i >= True -> True
vi = dt -> False
vi < dt -> True
vi >= dt -> False
vi = vt -> False
vi < vt -> True
vi >= vt -> False
vi = o -> False
vi < o -> False
vi >= o -> True
vi = vo -> False
vi < vo -> False
vi >= vo -> True
vi = i -> True
vi < i -> False
vi >= i -> True
vi = vi -> True
vi < vi -> False
vi >= vi -> True
vi = vn -> Null
vi < vn -> Null
vi >= vn -> Null
vi = ve -> False
vi < ve -> False
vi >= ve -> True
vi = "7" -> True
vi < "7" -> False
vi >= "7" -> True
vi = vs -> False
vi < vs -> True
vi >= vs -> False
vi = s -> False
vi < s -> True
vi >= s -> False
vi = vm -> False
vi < vm -> False
vi >= vm -> True
vi = #1/1/2000# -> False
vi < #1/1/2000# -> True
vi >= #1/1/2000# -> False
vi = True -> False
vi < True -> False
vi >= True -> True
vm = dt -> False
vm < dt -> True
vm >= dt -> False
vm = vt -> False
vm < vt -> True
vm >= vt -> False
vm = o -> False
vm < o -> False
vm >= o -> True
vm = vo -> False
vm < vo -> False
vm >= vo -> True
vm = i -> False
vm < i -> True
vm >= i -> False
vm = vi -> False
vm < vi -> True
vm >= vi -> False
vm = vn -> Null
vm < vn -> Null
vm >= vn -> Null
vm = ve -> False
vm < ve -> False
vm >= ve -> True
vm = "7" -> False
vm < "7" -> True
vm >= "7" -> False
vm = vs -> False
vm < vs -> True
vm >= vs -> False
vm = s -> False
vm < s -> True
vm >= s -> False
vm = vm -> True
vm < vm -> False
vm >= vm -> True
vm = #1/1/2000# -> False
vm < #1/1/2000# -> True
vm >= #1/1/2000# -> False
vm = True -> False
vm < True -> False
vm >= True -> True
vn < dt -> Null
vn >= dt -> Null
vn = vt -> Null
vn < vt -> Null
vn >= vt -> Null
vn < o -> Null
vn >= o -> Null
vn = vo -> Null
vn < vo -> Null
vn >= vo -> Null
vn < i -> Null
vn >= i -> Null
vn < vi -> Null
vn >= vi -> Null
vn < vn -> Null
vn >= vn -> Null
vn < ve -> Null
vn >= ve -> Null
vn = "7" -> Null
vn < "7" -> Null
vn >= "7" -> Null
vn < vs -> Null
vn >= vs -> Null
vn = s -> Null
vn < s -> Null
vn >= s -> Null
vn = vm -> Null
vn < vm -> Null
vn >= vm -> Null
vn = #1/1/2000# -> Null
vn < #1/1/2000# -> Null
vn >= #1/1/2000# -> Null
vn = True -> Null
vn < True -> Null
vn >= True -> Null
ve = dt -> False
ve < dt -> True
ve >= dt -> False
ve = vt -> False
ve < vt -> True
ve >= vt -> False
ve = o -> False
ve < o -> False
ve >= o -> True
ve = vo -> False
ve < vo -> False
ve >= vo -> True
ve = i -> False
ve < i -> True
ve >= i -> False
ve = vi -> False
ve < vi -> True
ve >= vi -> False
ve = vn -> Null
ve < vn -> Null
ve >= vn -> Null
ve = ve -> True
ve < ve -> False
ve >= ve -> True
ve = "7" -> False
ve < "7" -> True
ve >= "7" -> False
ve = vs -> False
ve < vs -> True
ve >= vs -> False
ve = s -> False
ve < s -> True
ve >= s -> False
ve = vm -> False
ve < vm -> True
ve >= vm -> False
ve = #1/1/2000# -> False
ve < #1/1/2000# -> True
ve >= #1/1/2000# -> False
ve = True -> False
ve < True -> False
ve >= True -> True
c = dt -> False
c < dt -> True
c >= dt -> False
c = vt -> False
c < vt -> True
c >= vt -> False
c = o -> False
c < o -> False
c >= o -> True
c = vo -> False
c < vo -> False
c >= vo -> True
c = i -> False
c < i -> True
c >= i -> False
c = vi -> False
c < vi -> True
c >= vi -> False
c = vn -> Null
c < vn -> Null
c >= vn -> Null
c = ve -> False
c < ve -> False
c >= ve -> True
c = "7" -> False
c < "7" -> True
c >= "7" -> False
c = vs -> False
c < vs -> True
c >= vs -> False
c = s -> E13
c < s -> E13
c >= s -> E13
c = vm -> False
c < vm -> False
c >= vm -> True
c = #1/1/2000# -> False
c < #1/1/2000# -> True
c >= #1/1/2000# -> False
c = True -> False
c < True -> False
c >= True -> True
```

#### Dates and Singles compared

```text
#1/2/2003 6:00:00 AM# = 37623.25 -> True
#1/2/2003# = 37623 -> True
#1/2/2003# > 36526 -> True
Now > 1 -> True
(dt - 0) = 0 -> False
dt = CDbl(dt) -> True
DateSerial(1899, 12, 30) = 0 -> True
dt = 46378.3: f = 46378.3: dt = f -> False
dt = 46378.3: f = 46378.3: f = dt -> False
dt = 46378.3: f = 46378.3: dt <> f -> True
dt = 46378.3: f = 46378.3: f <> dt -> True
dt = 46378.3: f = 46378.3: dt < f -> True
dt = 46378.3: f = 46378.3: f < dt -> False
dt = 46378.3: f = 46378.3: dt > f -> False
dt = 46378.3: f = 46378.3: f > dt -> True
dt = 46378.3: f = 46378.3: dt <= f -> True
dt = 46378.3: f = 46378.3: f <= dt -> False
dt = 46378.3: f = 46378.3: dt >= f -> False
dt = 46378.3: f = 46378.3: f >= dt -> True
vt = CDate(46378.3): vf = CSng(46378.3): vt = vf -> True
vt = CDate(46378.3): vf = CSng(46378.3): vf = vt -> True
vt = CDate(46378.3): vf = CSng(46378.3): vt <> vf -> False
vt = CDate(46378.3): vf = CSng(46378.3): vf <> vt -> False
vt = CDate(46378.3): vf = CSng(46378.3): vt < vf -> False
vt = CDate(46378.3): vf = CSng(46378.3): vf < vt -> False
vt = CDate(46378.3): vf = CSng(46378.3): vt > vf -> False
vt = CDate(46378.3): vf = CSng(46378.3): vf > vt -> False
vt = CDate(46378.3): vf = CSng(46378.3): vt <= vf -> True
vt = CDate(46378.3): vf = CSng(46378.3): vf <= vt -> True
vt = CDate(46378.3): vf = CSng(46378.3): vt >= vf -> True
vt = CDate(46378.3): vf = CSng(46378.3): vf >= vt -> True
dt = 46378.3: vf = CSng(46378.3): dt = vf -> True
dt = 46378.3: vf = CSng(46378.3): vf = dt -> True
dt = 46378.3: vf = CSng(46378.3): dt <> vf -> False
dt = 46378.3: vf = CSng(46378.3): vf <> dt -> False
dt = 46378.3: vf = CSng(46378.3): dt < vf -> False
dt = 46378.3: vf = CSng(46378.3): vf < dt -> False
dt = 46378.3: vf = CSng(46378.3): dt > vf -> False
dt = 46378.3: vf = CSng(46378.3): vf > dt -> False
dt = 46378.3: vf = CSng(46378.3): dt <= vf -> True
dt = 46378.3: vf = CSng(46378.3): vf <= dt -> True
dt = 46378.3: vf = CSng(46378.3): dt >= vf -> True
dt = 46378.3: vf = CSng(46378.3): vf >= dt -> True
vt = CDate(46378.3): f = 46378.3: vt = f -> True
vt = CDate(46378.3): f = 46378.3: f = vt -> True
vt = CDate(46378.3): f = 46378.3: vt <> f -> False
vt = CDate(46378.3): f = 46378.3: f <> vt -> False
vt = CDate(46378.3): f = 46378.3: vt < f -> False
vt = CDate(46378.3): f = 46378.3: f < vt -> False
vt = CDate(46378.3): f = 46378.3: vt > f -> False
vt = CDate(46378.3): f = 46378.3: f > vt -> False
vt = CDate(46378.3): f = 46378.3: vt <= f -> True
vt = CDate(46378.3): f = 46378.3: f <= vt -> True
vt = CDate(46378.3): f = 46378.3: vt >= f -> True
vt = CDate(46378.3): f = 46378.3: f >= vt -> True
d = 46378.3: f = 46378.3: d = f -> True
d = 46378.3: f = 46378.3: f = d -> True
d = 46378.3: f = 46378.3: d <> f -> False
d = 46378.3: f = 46378.3: f <> d -> False
d = 46378.3: f = 46378.3: d < f -> False
d = 46378.3: f = 46378.3: f < d -> False
d = 46378.3: f = 46378.3: d > f -> False
d = 46378.3: f = 46378.3: f > d -> False
d = 46378.3: f = 46378.3: d <= f -> True
d = 46378.3: f = 46378.3: f <= d -> True
d = 46378.3: f = 46378.3: d >= f -> True
d = 46378.3: f = 46378.3: f >= d -> True
vd = CDbl(46378.3): vf = CSng(46378.3): vd = vf -> True
vd = CDbl(46378.3): vf = CSng(46378.3): vf = vd -> True
vd = CDbl(46378.3): vf = CSng(46378.3): vd <> vf -> False
vd = CDbl(46378.3): vf = CSng(46378.3): vf <> vd -> False
vd = CDbl(46378.3): vf = CSng(46378.3): vd < vf -> False
vd = CDbl(46378.3): vf = CSng(46378.3): vf < vd -> False
vd = CDbl(46378.3): vf = CSng(46378.3): vd > vf -> False
vd = CDbl(46378.3): vf = CSng(46378.3): vf > vd -> False
vd = CDbl(46378.3): vf = CSng(46378.3): vd <= vf -> True
vd = CDbl(46378.3): vf = CSng(46378.3): vf <= vd -> True
vd = CDbl(46378.3): vf = CSng(46378.3): vd >= vf -> True
vd = CDbl(46378.3): vf = CSng(46378.3): vf >= vd -> True
dt = 0.1: f = 0.1: dt = f -> False
dt = 0.1: f = 0.1: f = dt -> False
dt = 0.1: f = 0.1: dt <> f -> True
dt = 0.1: f = 0.1: f <> dt -> True
dt = 0.1: f = 0.1: dt < f -> True
dt = 0.1: f = 0.1: f < dt -> False
dt = 0.1: f = 0.1: dt > f -> False
dt = 0.1: f = 0.1: f > dt -> True
dt = 0.1: f = 0.1: dt <= f -> True
dt = 0.1: f = 0.1: f <= dt -> False
dt = 0.1: f = 0.1: dt >= f -> False
dt = 0.1: f = 0.1: f >= dt -> True
vt = CDate(0.1): vf = CSng(0.1): vt = vf -> True
vt = CDate(0.1): vf = CSng(0.1): vf = vt -> True
vt = CDate(0.1): vf = CSng(0.1): vt <> vf -> False
vt = CDate(0.1): vf = CSng(0.1): vf <> vt -> False
vt = CDate(0.1): vf = CSng(0.1): vt < vf -> False
vt = CDate(0.1): vf = CSng(0.1): vf < vt -> False
vt = CDate(0.1): vf = CSng(0.1): vt > vf -> False
vt = CDate(0.1): vf = CSng(0.1): vf > vt -> False
vt = CDate(0.1): vf = CSng(0.1): vt <= vf -> True
vt = CDate(0.1): vf = CSng(0.1): vf <= vt -> True
vt = CDate(0.1): vf = CSng(0.1): vt >= vf -> True
vt = CDate(0.1): vf = CSng(0.1): vf >= vt -> True
dt = 0.1: vf = CSng(0.1): dt = vf -> True
dt = 0.1: vf = CSng(0.1): vf = dt -> True
dt = 0.1: vf = CSng(0.1): dt <> vf -> False
dt = 0.1: vf = CSng(0.1): vf <> dt -> False
dt = 0.1: vf = CSng(0.1): dt < vf -> False
dt = 0.1: vf = CSng(0.1): vf < dt -> False
dt = 0.1: vf = CSng(0.1): dt > vf -> False
dt = 0.1: vf = CSng(0.1): vf > dt -> False
dt = 0.1: vf = CSng(0.1): dt <= vf -> True
dt = 0.1: vf = CSng(0.1): vf <= dt -> True
dt = 0.1: vf = CSng(0.1): dt >= vf -> True
dt = 0.1: vf = CSng(0.1): vf >= dt -> True
vt = CDate(0.1): f = 0.1: vt = f -> True
vt = CDate(0.1): f = 0.1: f = vt -> True
vt = CDate(0.1): f = 0.1: vt <> f -> False
vt = CDate(0.1): f = 0.1: f <> vt -> False
vt = CDate(0.1): f = 0.1: vt < f -> False
vt = CDate(0.1): f = 0.1: f < vt -> False
vt = CDate(0.1): f = 0.1: vt > f -> False
vt = CDate(0.1): f = 0.1: f > vt -> False
vt = CDate(0.1): f = 0.1: vt <= f -> True
vt = CDate(0.1): f = 0.1: f <= vt -> True
vt = CDate(0.1): f = 0.1: vt >= f -> True
vt = CDate(0.1): f = 0.1: f >= vt -> True
d = 0.1: f = 0.1: d = f -> True
d = 0.1: f = 0.1: f = d -> True
d = 0.1: f = 0.1: d <> f -> False
d = 0.1: f = 0.1: f <> d -> False
d = 0.1: f = 0.1: d < f -> False
d = 0.1: f = 0.1: f < d -> False
d = 0.1: f = 0.1: d > f -> False
d = 0.1: f = 0.1: f > d -> False
d = 0.1: f = 0.1: d <= f -> True
d = 0.1: f = 0.1: f <= d -> True
d = 0.1: f = 0.1: d >= f -> True
d = 0.1: f = 0.1: f >= d -> True
vd = CDbl(0.1): vf = CSng(0.1): vd = vf -> True
vd = CDbl(0.1): vf = CSng(0.1): vf = vd -> True
vd = CDbl(0.1): vf = CSng(0.1): vd <> vf -> False
vd = CDbl(0.1): vf = CSng(0.1): vf <> vd -> False
vd = CDbl(0.1): vf = CSng(0.1): vd < vf -> False
vd = CDbl(0.1): vf = CSng(0.1): vf < vd -> False
vd = CDbl(0.1): vf = CSng(0.1): vd > vf -> False
vd = CDbl(0.1): vf = CSng(0.1): vf > vd -> False
vd = CDbl(0.1): vf = CSng(0.1): vd <= vf -> True
vd = CDbl(0.1): vf = CSng(0.1): vf <= vd -> True
vd = CDbl(0.1): vf = CSng(0.1): vd >= vf -> True
vd = CDbl(0.1): vf = CSng(0.1): vf >= vd -> True
dt = 16777217: f = 16777217: dt = f -> E6
dt = 16777217: f = 16777217: f = dt -> E6
dt = 16777217: f = 16777217: dt <> f -> E6
dt = 16777217: f = 16777217: f <> dt -> E6
dt = 16777217: f = 16777217: dt < f -> E6
dt = 16777217: f = 16777217: f < dt -> E6
dt = 16777217: f = 16777217: dt > f -> E6
dt = 16777217: f = 16777217: f > dt -> E6
dt = 16777217: f = 16777217: dt <= f -> E6
dt = 16777217: f = 16777217: f <= dt -> E6
dt = 16777217: f = 16777217: dt >= f -> E6
dt = 16777217: f = 16777217: f >= dt -> E6
vt = CDate(16777217): vf = CSng(16777217): vt = vf -> E6
vt = CDate(16777217): vf = CSng(16777217): vf = vt -> E6
vt = CDate(16777217): vf = CSng(16777217): vt <> vf -> E6
vt = CDate(16777217): vf = CSng(16777217): vf <> vt -> E6
vt = CDate(16777217): vf = CSng(16777217): vt < vf -> E6
vt = CDate(16777217): vf = CSng(16777217): vf < vt -> E6
vt = CDate(16777217): vf = CSng(16777217): vt > vf -> E6
vt = CDate(16777217): vf = CSng(16777217): vf > vt -> E6
vt = CDate(16777217): vf = CSng(16777217): vt <= vf -> E6
vt = CDate(16777217): vf = CSng(16777217): vf <= vt -> E6
vt = CDate(16777217): vf = CSng(16777217): vt >= vf -> E6
vt = CDate(16777217): vf = CSng(16777217): vf >= vt -> E6
dt = 16777217: vf = CSng(16777217): dt = vf -> E6
dt = 16777217: vf = CSng(16777217): vf = dt -> E6
dt = 16777217: vf = CSng(16777217): dt <> vf -> E6
dt = 16777217: vf = CSng(16777217): vf <> dt -> E6
dt = 16777217: vf = CSng(16777217): dt < vf -> E6
dt = 16777217: vf = CSng(16777217): vf < dt -> E6
dt = 16777217: vf = CSng(16777217): dt > vf -> E6
dt = 16777217: vf = CSng(16777217): vf > dt -> E6
dt = 16777217: vf = CSng(16777217): dt <= vf -> E6
dt = 16777217: vf = CSng(16777217): vf <= dt -> E6
dt = 16777217: vf = CSng(16777217): dt >= vf -> E6
dt = 16777217: vf = CSng(16777217): vf >= dt -> E6
vt = CDate(16777217): f = 16777217: vt = f -> E6
vt = CDate(16777217): f = 16777217: f = vt -> E6
vt = CDate(16777217): f = 16777217: vt <> f -> E6
vt = CDate(16777217): f = 16777217: f <> vt -> E6
vt = CDate(16777217): f = 16777217: vt < f -> E6
vt = CDate(16777217): f = 16777217: f < vt -> E6
vt = CDate(16777217): f = 16777217: vt > f -> E6
vt = CDate(16777217): f = 16777217: f > vt -> E6
vt = CDate(16777217): f = 16777217: vt <= f -> E6
vt = CDate(16777217): f = 16777217: f <= vt -> E6
vt = CDate(16777217): f = 16777217: vt >= f -> E6
vt = CDate(16777217): f = 16777217: f >= vt -> E6
d = 16777217: f = 16777217: d = f -> True
d = 16777217: f = 16777217: f = d -> True
d = 16777217: f = 16777217: d <> f -> False
d = 16777217: f = 16777217: f <> d -> False
d = 16777217: f = 16777217: d < f -> False
d = 16777217: f = 16777217: f < d -> False
d = 16777217: f = 16777217: d > f -> False
d = 16777217: f = 16777217: f > d -> False
d = 16777217: f = 16777217: d <= f -> True
d = 16777217: f = 16777217: f <= d -> True
d = 16777217: f = 16777217: d >= f -> True
d = 16777217: f = 16777217: f >= d -> True
vd = CDbl(16777217): vf = CSng(16777217): vd = vf -> True
vd = CDbl(16777217): vf = CSng(16777217): vf = vd -> True
vd = CDbl(16777217): vf = CSng(16777217): vd <> vf -> False
vd = CDbl(16777217): vf = CSng(16777217): vf <> vd -> False
vd = CDbl(16777217): vf = CSng(16777217): vd < vf -> False
vd = CDbl(16777217): vf = CSng(16777217): vf < vd -> False
vd = CDbl(16777217): vf = CSng(16777217): vd > vf -> False
vd = CDbl(16777217): vf = CSng(16777217): vf > vd -> False
vd = CDbl(16777217): vf = CSng(16777217): vd <= vf -> True
vd = CDbl(16777217): vf = CSng(16777217): vf <= vd -> True
vd = CDbl(16777217): vf = CSng(16777217): vd >= vf -> True
vd = CDbl(16777217): vf = CSng(16777217): vf >= vd -> True
dt = 1.0000001: f = 1: dt = f -> False
dt = 1.0000001: f = 1: f = dt -> False
dt = 1.0000001: f = 1: dt <> f -> True
dt = 1.0000001: f = 1: f <> dt -> True
dt = 1.0000001: f = 1: dt < f -> False
dt = 1.0000001: f = 1: f < dt -> True
dt = 1.0000001: f = 1: dt > f -> True
dt = 1.0000001: f = 1: f > dt -> False
dt = 1.0000001: f = 1: dt <= f -> False
dt = 1.0000001: f = 1: f <= dt -> True
dt = 1.0000001: f = 1: dt >= f -> True
dt = 1.0000001: f = 1: f >= dt -> False
vt = CDate(1.0000001): vf = CSng(1): vt = vf -> False
vt = CDate(1.0000001): vf = CSng(1): vf = vt -> False
vt = CDate(1.0000001): vf = CSng(1): vt <> vf -> True
vt = CDate(1.0000001): vf = CSng(1): vf <> vt -> True
vt = CDate(1.0000001): vf = CSng(1): vt < vf -> False
vt = CDate(1.0000001): vf = CSng(1): vf < vt -> True
vt = CDate(1.0000001): vf = CSng(1): vt > vf -> True
vt = CDate(1.0000001): vf = CSng(1): vf > vt -> False
vt = CDate(1.0000001): vf = CSng(1): vt <= vf -> False
vt = CDate(1.0000001): vf = CSng(1): vf <= vt -> True
vt = CDate(1.0000001): vf = CSng(1): vt >= vf -> True
vt = CDate(1.0000001): vf = CSng(1): vf >= vt -> False
dt = 1.0000001: vf = CSng(1): dt = vf -> False
dt = 1.0000001: vf = CSng(1): vf = dt -> False
dt = 1.0000001: vf = CSng(1): dt <> vf -> True
dt = 1.0000001: vf = CSng(1): vf <> dt -> True
dt = 1.0000001: vf = CSng(1): dt < vf -> False
dt = 1.0000001: vf = CSng(1): vf < dt -> True
dt = 1.0000001: vf = CSng(1): dt > vf -> True
dt = 1.0000001: vf = CSng(1): vf > dt -> False
dt = 1.0000001: vf = CSng(1): dt <= vf -> False
dt = 1.0000001: vf = CSng(1): vf <= dt -> True
dt = 1.0000001: vf = CSng(1): dt >= vf -> True
dt = 1.0000001: vf = CSng(1): vf >= dt -> False
vt = CDate(1.0000001): f = 1: vt = f -> False
vt = CDate(1.0000001): f = 1: f = vt -> False
vt = CDate(1.0000001): f = 1: vt <> f -> True
vt = CDate(1.0000001): f = 1: f <> vt -> True
vt = CDate(1.0000001): f = 1: vt < f -> False
vt = CDate(1.0000001): f = 1: f < vt -> True
vt = CDate(1.0000001): f = 1: vt > f -> True
vt = CDate(1.0000001): f = 1: f > vt -> False
vt = CDate(1.0000001): f = 1: vt <= f -> False
vt = CDate(1.0000001): f = 1: f <= vt -> True
vt = CDate(1.0000001): f = 1: vt >= f -> True
vt = CDate(1.0000001): f = 1: f >= vt -> False
d = 1.0000001: f = 1: d = f -> False
d = 1.0000001: f = 1: f = d -> False
d = 1.0000001: f = 1: d <> f -> True
d = 1.0000001: f = 1: f <> d -> True
d = 1.0000001: f = 1: d < f -> False
d = 1.0000001: f = 1: f < d -> True
d = 1.0000001: f = 1: d > f -> True
d = 1.0000001: f = 1: f > d -> False
d = 1.0000001: f = 1: d <= f -> False
d = 1.0000001: f = 1: f <= d -> True
d = 1.0000001: f = 1: d >= f -> True
d = 1.0000001: f = 1: f >= d -> False
vd = CDbl(1.0000001): vf = CSng(1): vd = vf -> False
vd = CDbl(1.0000001): vf = CSng(1): vf = vd -> False
vd = CDbl(1.0000001): vf = CSng(1): vd <> vf -> True
vd = CDbl(1.0000001): vf = CSng(1): vf <> vd -> True
vd = CDbl(1.0000001): vf = CSng(1): vd < vf -> False
vd = CDbl(1.0000001): vf = CSng(1): vf < vd -> True
vd = CDbl(1.0000001): vf = CSng(1): vd > vf -> True
vd = CDbl(1.0000001): vf = CSng(1): vf > vd -> False
vd = CDbl(1.0000001): vf = CSng(1): vd <= vf -> False
vd = CDbl(1.0000001): vf = CSng(1): vf <= vd -> True
vd = CDbl(1.0000001): vf = CSng(1): vd >= vf -> True
vd = CDbl(1.0000001): vf = CSng(1): vf >= vd -> False
dt = -1.3: f = -1.3: dt = f -> False
dt = -1.3: f = -1.3: f = dt -> False
dt = -1.3: f = -1.3: dt <> f -> True
dt = -1.3: f = -1.3: f <> dt -> True
dt = -1.3: f = -1.3: dt < f -> True
dt = -1.3: f = -1.3: f < dt -> False
dt = -1.3: f = -1.3: dt > f -> False
dt = -1.3: f = -1.3: f > dt -> True
dt = -1.3: f = -1.3: dt <= f -> True
dt = -1.3: f = -1.3: f <= dt -> False
dt = -1.3: f = -1.3: dt >= f -> False
dt = -1.3: f = -1.3: f >= dt -> True
vt = CDate(-1.3): vf = CSng(-1.3): vt = vf -> True
vt = CDate(-1.3): vf = CSng(-1.3): vf = vt -> True
vt = CDate(-1.3): vf = CSng(-1.3): vt <> vf -> False
vt = CDate(-1.3): vf = CSng(-1.3): vf <> vt -> False
vt = CDate(-1.3): vf = CSng(-1.3): vt < vf -> False
vt = CDate(-1.3): vf = CSng(-1.3): vf < vt -> False
vt = CDate(-1.3): vf = CSng(-1.3): vt > vf -> False
vt = CDate(-1.3): vf = CSng(-1.3): vf > vt -> False
vt = CDate(-1.3): vf = CSng(-1.3): vt <= vf -> True
vt = CDate(-1.3): vf = CSng(-1.3): vf <= vt -> True
vt = CDate(-1.3): vf = CSng(-1.3): vt >= vf -> True
vt = CDate(-1.3): vf = CSng(-1.3): vf >= vt -> True
dt = -1.3: vf = CSng(-1.3): dt = vf -> True
dt = -1.3: vf = CSng(-1.3): vf = dt -> True
dt = -1.3: vf = CSng(-1.3): dt <> vf -> False
dt = -1.3: vf = CSng(-1.3): vf <> dt -> False
dt = -1.3: vf = CSng(-1.3): dt < vf -> False
dt = -1.3: vf = CSng(-1.3): vf < dt -> False
dt = -1.3: vf = CSng(-1.3): dt > vf -> False
dt = -1.3: vf = CSng(-1.3): vf > dt -> False
dt = -1.3: vf = CSng(-1.3): dt <= vf -> True
dt = -1.3: vf = CSng(-1.3): vf <= dt -> True
dt = -1.3: vf = CSng(-1.3): dt >= vf -> True
dt = -1.3: vf = CSng(-1.3): vf >= dt -> True
vt = CDate(-1.3): f = -1.3: vt = f -> True
vt = CDate(-1.3): f = -1.3: f = vt -> True
vt = CDate(-1.3): f = -1.3: vt <> f -> False
vt = CDate(-1.3): f = -1.3: f <> vt -> False
vt = CDate(-1.3): f = -1.3: vt < f -> False
vt = CDate(-1.3): f = -1.3: f < vt -> False
vt = CDate(-1.3): f = -1.3: vt > f -> False
vt = CDate(-1.3): f = -1.3: f > vt -> False
vt = CDate(-1.3): f = -1.3: vt <= f -> True
vt = CDate(-1.3): f = -1.3: f <= vt -> True
vt = CDate(-1.3): f = -1.3: vt >= f -> True
vt = CDate(-1.3): f = -1.3: f >= vt -> True
d = -1.3: f = -1.3: d = f -> True
d = -1.3: f = -1.3: f = d -> True
d = -1.3: f = -1.3: d <> f -> False
d = -1.3: f = -1.3: f <> d -> False
d = -1.3: f = -1.3: d < f -> False
d = -1.3: f = -1.3: f < d -> False
d = -1.3: f = -1.3: d > f -> False
d = -1.3: f = -1.3: f > d -> False
d = -1.3: f = -1.3: d <= f -> True
d = -1.3: f = -1.3: f <= d -> True
d = -1.3: f = -1.3: d >= f -> True
d = -1.3: f = -1.3: f >= d -> True
vd = CDbl(-1.3): vf = CSng(-1.3): vd = vf -> True
vd = CDbl(-1.3): vf = CSng(-1.3): vf = vd -> True
vd = CDbl(-1.3): vf = CSng(-1.3): vd <> vf -> False
vd = CDbl(-1.3): vf = CSng(-1.3): vf <> vd -> False
vd = CDbl(-1.3): vf = CSng(-1.3): vd < vf -> False
vd = CDbl(-1.3): vf = CSng(-1.3): vf < vd -> False
vd = CDbl(-1.3): vf = CSng(-1.3): vd > vf -> False
vd = CDbl(-1.3): vf = CSng(-1.3): vf > vd -> False
vd = CDbl(-1.3): vf = CSng(-1.3): vd <= vf -> True
vd = CDbl(-1.3): vf = CSng(-1.3): vf <= vd -> True
vd = CDbl(-1.3): vf = CSng(-1.3): vd >= vf -> True
vd = CDbl(-1.3): vf = CSng(-1.3): vf >= vd -> True
dt = 2.12345678: c = 2.1235: dt = c -> False
dt = 2.12345678: c = 2.1235: c = dt -> False
dt = 2.12345678: c = 2.1235: dt <> c -> True
dt = 2.12345678: c = 2.1235: c <> dt -> True
dt = 2.12345678: c = 2.1235: dt < c -> True
dt = 2.12345678: c = 2.1235: c < dt -> False
dt = 2.12345678: c = 2.1235: dt > c -> False
dt = 2.12345678: c = 2.1235: c > dt -> True
dt = 2.12345678: c = 2.1235: dt <= c -> True
dt = 2.12345678: c = 2.1235: c <= dt -> False
dt = 2.12345678: c = 2.1235: dt >= c -> False
dt = 2.12345678: c = 2.1235: c >= dt -> True
vt = CDate(2.12345678): vc = CCur(2.1235): vt = vc -> True
vt = CDate(2.12345678): vc = CCur(2.1235): vc = vt -> True
vt = CDate(2.12345678): vc = CCur(2.1235): vt <> vc -> False
vt = CDate(2.12345678): vc = CCur(2.1235): vc <> vt -> False
vt = CDate(2.12345678): vc = CCur(2.1235): vt < vc -> False
vt = CDate(2.12345678): vc = CCur(2.1235): vc < vt -> False
vt = CDate(2.12345678): vc = CCur(2.1235): vt > vc -> False
vt = CDate(2.12345678): vc = CCur(2.1235): vc > vt -> False
vt = CDate(2.12345678): vc = CCur(2.1235): vt <= vc -> True
vt = CDate(2.12345678): vc = CCur(2.1235): vc <= vt -> True
vt = CDate(2.12345678): vc = CCur(2.1235): vt >= vc -> True
vt = CDate(2.12345678): vc = CCur(2.1235): vc >= vt -> True
dt = 2.12345678: vc = CCur(2.1235): dt = vc -> True
dt = 2.12345678: vc = CCur(2.1235): vc = dt -> True
dt = 2.12345678: vc = CCur(2.1235): dt <> vc -> False
dt = 2.12345678: vc = CCur(2.1235): vc <> dt -> False
dt = 2.12345678: vc = CCur(2.1235): dt < vc -> False
dt = 2.12345678: vc = CCur(2.1235): vc < dt -> False
dt = 2.12345678: vc = CCur(2.1235): dt > vc -> False
dt = 2.12345678: vc = CCur(2.1235): vc > dt -> False
dt = 2.12345678: vc = CCur(2.1235): dt <= vc -> True
dt = 2.12345678: vc = CCur(2.1235): vc <= dt -> True
dt = 2.12345678: vc = CCur(2.1235): dt >= vc -> True
dt = 2.12345678: vc = CCur(2.1235): vc >= dt -> True
vt = CDate(2.12345678): c = 2.1235: vt = c -> True
vt = CDate(2.12345678): c = 2.1235: c = vt -> True
vt = CDate(2.12345678): c = 2.1235: vt <> c -> False
vt = CDate(2.12345678): c = 2.1235: c <> vt -> False
vt = CDate(2.12345678): c = 2.1235: vt < c -> False
vt = CDate(2.12345678): c = 2.1235: c < vt -> False
vt = CDate(2.12345678): c = 2.1235: vt > c -> False
vt = CDate(2.12345678): c = 2.1235: c > vt -> False
vt = CDate(2.12345678): c = 2.1235: vt <= c -> True
vt = CDate(2.12345678): c = 2.1235: c <= vt -> True
vt = CDate(2.12345678): c = 2.1235: vt >= c -> True
vt = CDate(2.12345678): c = 2.1235: c >= vt -> True
d = 2.12345678: c = 2.1235: d = c -> True
d = 2.12345678: c = 2.1235: c = d -> True
d = 2.12345678: c = 2.1235: d <> c -> False
d = 2.12345678: c = 2.1235: c <> d -> False
d = 2.12345678: c = 2.1235: d < c -> False
d = 2.12345678: c = 2.1235: c < d -> False
d = 2.12345678: c = 2.1235: d > c -> False
d = 2.12345678: c = 2.1235: c > d -> False
d = 2.12345678: c = 2.1235: d <= c -> True
d = 2.12345678: c = 2.1235: c <= d -> True
d = 2.12345678: c = 2.1235: d >= c -> True
d = 2.12345678: c = 2.1235: c >= d -> True
dt = 2.12349: c = 2.1234: dt = c -> False
dt = 2.12349: c = 2.1234: c = dt -> False
dt = 2.12349: c = 2.1234: dt <> c -> True
dt = 2.12349: c = 2.1234: c <> dt -> True
dt = 2.12349: c = 2.1234: dt < c -> False
dt = 2.12349: c = 2.1234: c < dt -> True
dt = 2.12349: c = 2.1234: dt > c -> True
dt = 2.12349: c = 2.1234: c > dt -> False
dt = 2.12349: c = 2.1234: dt <= c -> False
dt = 2.12349: c = 2.1234: c <= dt -> True
dt = 2.12349: c = 2.1234: dt >= c -> True
dt = 2.12349: c = 2.1234: c >= dt -> False
vt = CDate(2.12349): vc = CCur(2.1234): vt = vc -> False
vt = CDate(2.12349): vc = CCur(2.1234): vc = vt -> False
vt = CDate(2.12349): vc = CCur(2.1234): vt <> vc -> True
vt = CDate(2.12349): vc = CCur(2.1234): vc <> vt -> True
vt = CDate(2.12349): vc = CCur(2.1234): vt < vc -> False
vt = CDate(2.12349): vc = CCur(2.1234): vc < vt -> True
vt = CDate(2.12349): vc = CCur(2.1234): vt > vc -> True
vt = CDate(2.12349): vc = CCur(2.1234): vc > vt -> False
vt = CDate(2.12349): vc = CCur(2.1234): vt <= vc -> False
vt = CDate(2.12349): vc = CCur(2.1234): vc <= vt -> True
vt = CDate(2.12349): vc = CCur(2.1234): vt >= vc -> True
vt = CDate(2.12349): vc = CCur(2.1234): vc >= vt -> False
dt = 2.12349: vc = CCur(2.1234): dt = vc -> False
dt = 2.12349: vc = CCur(2.1234): vc = dt -> False
dt = 2.12349: vc = CCur(2.1234): dt <> vc -> True
dt = 2.12349: vc = CCur(2.1234): vc <> dt -> True
dt = 2.12349: vc = CCur(2.1234): dt < vc -> False
dt = 2.12349: vc = CCur(2.1234): vc < dt -> True
dt = 2.12349: vc = CCur(2.1234): dt > vc -> True
dt = 2.12349: vc = CCur(2.1234): vc > dt -> False
dt = 2.12349: vc = CCur(2.1234): dt <= vc -> False
dt = 2.12349: vc = CCur(2.1234): vc <= dt -> True
dt = 2.12349: vc = CCur(2.1234): dt >= vc -> True
dt = 2.12349: vc = CCur(2.1234): vc >= dt -> False
vt = CDate(2.12349): c = 2.1234: vt = c -> False
vt = CDate(2.12349): c = 2.1234: c = vt -> False
vt = CDate(2.12349): c = 2.1234: vt <> c -> True
vt = CDate(2.12349): c = 2.1234: c <> vt -> True
vt = CDate(2.12349): c = 2.1234: vt < c -> False
vt = CDate(2.12349): c = 2.1234: c < vt -> True
vt = CDate(2.12349): c = 2.1234: vt > c -> True
vt = CDate(2.12349): c = 2.1234: c > vt -> False
vt = CDate(2.12349): c = 2.1234: vt <= c -> False
vt = CDate(2.12349): c = 2.1234: c <= vt -> True
vt = CDate(2.12349): c = 2.1234: vt >= c -> True
vt = CDate(2.12349): c = 2.1234: c >= vt -> False
d = 2.12349: c = 2.1234: d = c -> False
d = 2.12349: c = 2.1234: c = d -> False
d = 2.12349: c = 2.1234: d <> c -> True
d = 2.12349: c = 2.1234: c <> d -> True
d = 2.12349: c = 2.1234: d < c -> False
d = 2.12349: c = 2.1234: c < d -> True
d = 2.12349: c = 2.1234: d > c -> True
d = 2.12349: c = 2.1234: c > d -> False
d = 2.12349: c = 2.1234: d <= c -> False
d = 2.12349: c = 2.1234: c <= d -> True
d = 2.12349: c = 2.1234: d >= c -> True
d = 2.12349: c = 2.1234: c >= d -> False
dt = 0.00001: c = 0: dt = c -> False
dt = 0.00001: c = 0: c = dt -> False
dt = 0.00001: c = 0: dt <> c -> True
dt = 0.00001: c = 0: c <> dt -> True
dt = 0.00001: c = 0: dt < c -> False
dt = 0.00001: c = 0: c < dt -> True
dt = 0.00001: c = 0: dt > c -> True
dt = 0.00001: c = 0: c > dt -> False
dt = 0.00001: c = 0: dt <= c -> False
dt = 0.00001: c = 0: c <= dt -> True
dt = 0.00001: c = 0: dt >= c -> True
dt = 0.00001: c = 0: c >= dt -> False
vt = CDate(0.00001): vc = CCur(0): vt = vc -> True
vt = CDate(0.00001): vc = CCur(0): vc = vt -> True
vt = CDate(0.00001): vc = CCur(0): vt <> vc -> False
vt = CDate(0.00001): vc = CCur(0): vc <> vt -> False
vt = CDate(0.00001): vc = CCur(0): vt < vc -> False
vt = CDate(0.00001): vc = CCur(0): vc < vt -> False
vt = CDate(0.00001): vc = CCur(0): vt > vc -> False
vt = CDate(0.00001): vc = CCur(0): vc > vt -> False
vt = CDate(0.00001): vc = CCur(0): vt <= vc -> True
vt = CDate(0.00001): vc = CCur(0): vc <= vt -> True
vt = CDate(0.00001): vc = CCur(0): vt >= vc -> True
vt = CDate(0.00001): vc = CCur(0): vc >= vt -> True
dt = 0.00001: vc = CCur(0): dt = vc -> True
dt = 0.00001: vc = CCur(0): vc = dt -> True
dt = 0.00001: vc = CCur(0): dt <> vc -> False
dt = 0.00001: vc = CCur(0): vc <> dt -> False
dt = 0.00001: vc = CCur(0): dt < vc -> False
dt = 0.00001: vc = CCur(0): vc < dt -> False
dt = 0.00001: vc = CCur(0): dt > vc -> False
dt = 0.00001: vc = CCur(0): vc > dt -> False
dt = 0.00001: vc = CCur(0): dt <= vc -> True
dt = 0.00001: vc = CCur(0): vc <= dt -> True
dt = 0.00001: vc = CCur(0): dt >= vc -> True
dt = 0.00001: vc = CCur(0): vc >= dt -> True
vt = CDate(0.00001): c = 0: vt = c -> True
vt = CDate(0.00001): c = 0: c = vt -> True
vt = CDate(0.00001): c = 0: vt <> c -> False
vt = CDate(0.00001): c = 0: c <> vt -> False
vt = CDate(0.00001): c = 0: vt < c -> False
vt = CDate(0.00001): c = 0: c < vt -> False
vt = CDate(0.00001): c = 0: vt > c -> False
vt = CDate(0.00001): c = 0: c > vt -> False
vt = CDate(0.00001): c = 0: vt <= c -> True
vt = CDate(0.00001): c = 0: c <= vt -> True
vt = CDate(0.00001): c = 0: vt >= c -> True
vt = CDate(0.00001): c = 0: c >= vt -> True
d = 0.00001: c = 0: d = c -> True
d = 0.00001: c = 0: c = d -> True
d = 0.00001: c = 0: d <> c -> False
d = 0.00001: c = 0: c <> d -> False
d = 0.00001: c = 0: d < c -> False
d = 0.00001: c = 0: c < d -> False
d = 0.00001: c = 0: d > c -> False
d = 0.00001: c = 0: c > d -> False
d = 0.00001: c = 0: d <= c -> True
d = 0.00001: c = 0: c <= d -> True
d = 0.00001: c = 0: d >= c -> True
d = 0.00001: c = 0: c >= d -> True
dt = 46378.33333: c = 46378.3333: dt = c -> False
dt = 46378.33333: c = 46378.3333: c = dt -> False
dt = 46378.33333: c = 46378.3333: dt <> c -> True
dt = 46378.33333: c = 46378.3333: c <> dt -> True
dt = 46378.33333: c = 46378.3333: dt < c -> False
dt = 46378.33333: c = 46378.3333: c < dt -> True
dt = 46378.33333: c = 46378.3333: dt > c -> True
dt = 46378.33333: c = 46378.3333: c > dt -> False
dt = 46378.33333: c = 46378.3333: dt <= c -> False
dt = 46378.33333: c = 46378.3333: c <= dt -> True
dt = 46378.33333: c = 46378.3333: dt >= c -> True
dt = 46378.33333: c = 46378.3333: c >= dt -> False
vt = CDate(46378.33333): vc = CCur(46378.3333): vt = vc -> True
vt = CDate(46378.33333): vc = CCur(46378.3333): vc = vt -> True
vt = CDate(46378.33333): vc = CCur(46378.3333): vt <> vc -> False
vt = CDate(46378.33333): vc = CCur(46378.3333): vc <> vt -> False
vt = CDate(46378.33333): vc = CCur(46378.3333): vt < vc -> False
vt = CDate(46378.33333): vc = CCur(46378.3333): vc < vt -> False
vt = CDate(46378.33333): vc = CCur(46378.3333): vt > vc -> False
vt = CDate(46378.33333): vc = CCur(46378.3333): vc > vt -> False
vt = CDate(46378.33333): vc = CCur(46378.3333): vt <= vc -> True
vt = CDate(46378.33333): vc = CCur(46378.3333): vc <= vt -> True
vt = CDate(46378.33333): vc = CCur(46378.3333): vt >= vc -> True
vt = CDate(46378.33333): vc = CCur(46378.3333): vc >= vt -> True
dt = 46378.33333: vc = CCur(46378.3333): dt = vc -> True
dt = 46378.33333: vc = CCur(46378.3333): vc = dt -> True
dt = 46378.33333: vc = CCur(46378.3333): dt <> vc -> False
dt = 46378.33333: vc = CCur(46378.3333): vc <> dt -> False
dt = 46378.33333: vc = CCur(46378.3333): dt < vc -> False
dt = 46378.33333: vc = CCur(46378.3333): vc < dt -> False
dt = 46378.33333: vc = CCur(46378.3333): dt > vc -> False
dt = 46378.33333: vc = CCur(46378.3333): vc > dt -> False
dt = 46378.33333: vc = CCur(46378.3333): dt <= vc -> True
dt = 46378.33333: vc = CCur(46378.3333): vc <= dt -> True
dt = 46378.33333: vc = CCur(46378.3333): dt >= vc -> True
dt = 46378.33333: vc = CCur(46378.3333): vc >= dt -> True
vt = CDate(46378.33333): c = 46378.3333: vt = c -> True
vt = CDate(46378.33333): c = 46378.3333: c = vt -> True
vt = CDate(46378.33333): c = 46378.3333: vt <> c -> False
vt = CDate(46378.33333): c = 46378.3333: c <> vt -> False
vt = CDate(46378.33333): c = 46378.3333: vt < c -> False
vt = CDate(46378.33333): c = 46378.3333: c < vt -> False
vt = CDate(46378.33333): c = 46378.3333: vt > c -> False
vt = CDate(46378.33333): c = 46378.3333: c > vt -> False
vt = CDate(46378.33333): c = 46378.3333: vt <= c -> True
vt = CDate(46378.33333): c = 46378.3333: c <= vt -> True
vt = CDate(46378.33333): c = 46378.3333: vt >= c -> True
vt = CDate(46378.33333): c = 46378.3333: c >= vt -> True
d = 46378.33333: c = 46378.3333: d = c -> True
d = 46378.33333: c = 46378.3333: c = d -> True
d = 46378.33333: c = 46378.3333: d <> c -> False
d = 46378.33333: c = 46378.3333: c <> d -> False
d = 46378.33333: c = 46378.3333: d < c -> False
d = 46378.33333: c = 46378.3333: c < d -> False
d = 46378.33333: c = 46378.3333: d > c -> False
d = 46378.33333: c = 46378.3333: c > d -> False
d = 46378.33333: c = 46378.3333: d <= c -> True
d = 46378.33333: c = 46378.3333: c <= d -> True
d = 46378.33333: c = 46378.3333: d >= c -> True
d = 46378.33333: c = 46378.3333: c >= d -> True
dt = 1 / 3: vm = CDec("0.333333333333333"): dt = vm -> True
dt = 1 / 3: vm = CDec("0.333333333333333"): vm = dt -> True
dt = 1 / 3: vm = CDec("0.333333333333333"): dt <> vm -> False
dt = 1 / 3: vm = CDec("0.333333333333333"): vm <> dt -> False
dt = 1 / 3: vm = CDec("0.333333333333333"): dt < vm -> False
dt = 1 / 3: vm = CDec("0.333333333333333"): vm < dt -> False
dt = 1 / 3: vm = CDec("0.333333333333333"): dt > vm -> False
dt = 1 / 3: vm = CDec("0.333333333333333"): vm > dt -> False
dt = 1 / 3: vm = CDec("0.333333333333333"): dt <= vm -> True
dt = 1 / 3: vm = CDec("0.333333333333333"): vm <= dt -> True
dt = 1 / 3: vm = CDec("0.333333333333333"): dt >= vm -> True
dt = 1 / 3: vm = CDec("0.333333333333333"): vm >= dt -> True
vt = CDate(1 / 3): vm = CDec("0.333333333333333"): vt = vm -> True
vt = CDate(1 / 3): vm = CDec("0.333333333333333"): vm = vt -> True
vt = CDate(1 / 3): vm = CDec("0.333333333333333"): vt <> vm -> False
vt = CDate(1 / 3): vm = CDec("0.333333333333333"): vm <> vt -> False
vt = CDate(1 / 3): vm = CDec("0.333333333333333"): vt < vm -> False
vt = CDate(1 / 3): vm = CDec("0.333333333333333"): vm < vt -> False
vt = CDate(1 / 3): vm = CDec("0.333333333333333"): vt > vm -> False
vt = CDate(1 / 3): vm = CDec("0.333333333333333"): vm > vt -> False
vt = CDate(1 / 3): vm = CDec("0.333333333333333"): vt <= vm -> True
vt = CDate(1 / 3): vm = CDec("0.333333333333333"): vm <= vt -> True
vt = CDate(1 / 3): vm = CDec("0.333333333333333"): vt >= vm -> True
vt = CDate(1 / 3): vm = CDec("0.333333333333333"): vm >= vt -> True
d = 1 / 3: vm = CDec("0.333333333333333"): d = vm -> True
d = 1 / 3: vm = CDec("0.333333333333333"): vm = d -> True
d = 1 / 3: vm = CDec("0.333333333333333"): d <> vm -> False
d = 1 / 3: vm = CDec("0.333333333333333"): vm <> d -> False
d = 1 / 3: vm = CDec("0.333333333333333"): d < vm -> False
d = 1 / 3: vm = CDec("0.333333333333333"): vm < d -> False
d = 1 / 3: vm = CDec("0.333333333333333"): d > vm -> False
d = 1 / 3: vm = CDec("0.333333333333333"): vm > d -> False
d = 1 / 3: vm = CDec("0.333333333333333"): d <= vm -> True
d = 1 / 3: vm = CDec("0.333333333333333"): vm <= d -> True
d = 1 / 3: vm = CDec("0.333333333333333"): d >= vm -> True
d = 1 / 3: vm = CDec("0.333333333333333"): vm >= d -> True
dt = 1 / 3: vm = CDec("0.3333333333333333333"): dt = vm -> False
dt = 1 / 3: vm = CDec("0.3333333333333333333"): vm = dt -> False
dt = 1 / 3: vm = CDec("0.3333333333333333333"): dt <> vm -> True
dt = 1 / 3: vm = CDec("0.3333333333333333333"): vm <> dt -> True
dt = 1 / 3: vm = CDec("0.3333333333333333333"): dt < vm -> True
dt = 1 / 3: vm = CDec("0.3333333333333333333"): vm < dt -> False
dt = 1 / 3: vm = CDec("0.3333333333333333333"): dt > vm -> False
dt = 1 / 3: vm = CDec("0.3333333333333333333"): vm > dt -> True
dt = 1 / 3: vm = CDec("0.3333333333333333333"): dt <= vm -> True
dt = 1 / 3: vm = CDec("0.3333333333333333333"): vm <= dt -> False
dt = 1 / 3: vm = CDec("0.3333333333333333333"): dt >= vm -> False
dt = 1 / 3: vm = CDec("0.3333333333333333333"): vm >= dt -> True
vt = CDate(1 / 3): vm = CDec("0.3333333333333333333"): vt = vm -> False
vt = CDate(1 / 3): vm = CDec("0.3333333333333333333"): vm = vt -> False
vt = CDate(1 / 3): vm = CDec("0.3333333333333333333"): vt <> vm -> True
vt = CDate(1 / 3): vm = CDec("0.3333333333333333333"): vm <> vt -> True
vt = CDate(1 / 3): vm = CDec("0.3333333333333333333"): vt < vm -> True
vt = CDate(1 / 3): vm = CDec("0.3333333333333333333"): vm < vt -> False
vt = CDate(1 / 3): vm = CDec("0.3333333333333333333"): vt > vm -> False
vt = CDate(1 / 3): vm = CDec("0.3333333333333333333"): vm > vt -> True
vt = CDate(1 / 3): vm = CDec("0.3333333333333333333"): vt <= vm -> True
vt = CDate(1 / 3): vm = CDec("0.3333333333333333333"): vm <= vt -> False
vt = CDate(1 / 3): vm = CDec("0.3333333333333333333"): vt >= vm -> False
vt = CDate(1 / 3): vm = CDec("0.3333333333333333333"): vm >= vt -> True
d = 1 / 3: vm = CDec("0.3333333333333333333"): d = vm -> False
d = 1 / 3: vm = CDec("0.3333333333333333333"): vm = d -> False
d = 1 / 3: vm = CDec("0.3333333333333333333"): d <> vm -> True
d = 1 / 3: vm = CDec("0.3333333333333333333"): vm <> d -> True
d = 1 / 3: vm = CDec("0.3333333333333333333"): d < vm -> True
d = 1 / 3: vm = CDec("0.3333333333333333333"): vm < d -> False
d = 1 / 3: vm = CDec("0.3333333333333333333"): d > vm -> False
d = 1 / 3: vm = CDec("0.3333333333333333333"): vm > d -> True
d = 1 / 3: vm = CDec("0.3333333333333333333"): d <= vm -> True
d = 1 / 3: vm = CDec("0.3333333333333333333"): vm <= d -> False
d = 1 / 3: vm = CDec("0.3333333333333333333"): d >= vm -> False
d = 1 / 3: vm = CDec("0.3333333333333333333"): vm >= d -> True
dt = 0.1: vm = CDec("0.1"): dt = vm -> True
dt = 0.1: vm = CDec("0.1"): vm = dt -> True
dt = 0.1: vm = CDec("0.1"): dt <> vm -> False
dt = 0.1: vm = CDec("0.1"): vm <> dt -> False
dt = 0.1: vm = CDec("0.1"): dt < vm -> False
dt = 0.1: vm = CDec("0.1"): vm < dt -> False
dt = 0.1: vm = CDec("0.1"): dt > vm -> False
dt = 0.1: vm = CDec("0.1"): vm > dt -> False
dt = 0.1: vm = CDec("0.1"): dt <= vm -> True
dt = 0.1: vm = CDec("0.1"): vm <= dt -> True
dt = 0.1: vm = CDec("0.1"): dt >= vm -> True
dt = 0.1: vm = CDec("0.1"): vm >= dt -> True
vt = CDate(0.1): vm = CDec("0.1"): vt = vm -> True
vt = CDate(0.1): vm = CDec("0.1"): vm = vt -> True
vt = CDate(0.1): vm = CDec("0.1"): vt <> vm -> False
vt = CDate(0.1): vm = CDec("0.1"): vm <> vt -> False
vt = CDate(0.1): vm = CDec("0.1"): vt < vm -> False
vt = CDate(0.1): vm = CDec("0.1"): vm < vt -> False
vt = CDate(0.1): vm = CDec("0.1"): vt > vm -> False
vt = CDate(0.1): vm = CDec("0.1"): vm > vt -> False
vt = CDate(0.1): vm = CDec("0.1"): vt <= vm -> True
vt = CDate(0.1): vm = CDec("0.1"): vm <= vt -> True
vt = CDate(0.1): vm = CDec("0.1"): vt >= vm -> True
vt = CDate(0.1): vm = CDec("0.1"): vm >= vt -> True
d = 0.1: vm = CDec("0.1"): d = vm -> True
d = 0.1: vm = CDec("0.1"): vm = d -> True
d = 0.1: vm = CDec("0.1"): d <> vm -> False
d = 0.1: vm = CDec("0.1"): vm <> d -> False
d = 0.1: vm = CDec("0.1"): d < vm -> False
d = 0.1: vm = CDec("0.1"): vm < d -> False
d = 0.1: vm = CDec("0.1"): d > vm -> False
d = 0.1: vm = CDec("0.1"): vm > d -> False
d = 0.1: vm = CDec("0.1"): d <= vm -> True
d = 0.1: vm = CDec("0.1"): vm <= d -> True
d = 0.1: vm = CDec("0.1"): d >= vm -> True
d = 0.1: vm = CDec("0.1"): vm >= d -> True
dt = 0.1: vm = CDec("0.1000000000000000055"): dt = vm -> False
dt = 0.1: vm = CDec("0.1000000000000000055"): vm = dt -> False
dt = 0.1: vm = CDec("0.1000000000000000055"): dt <> vm -> True
dt = 0.1: vm = CDec("0.1000000000000000055"): vm <> dt -> True
dt = 0.1: vm = CDec("0.1000000000000000055"): dt < vm -> True
dt = 0.1: vm = CDec("0.1000000000000000055"): vm < dt -> False
dt = 0.1: vm = CDec("0.1000000000000000055"): dt > vm -> False
dt = 0.1: vm = CDec("0.1000000000000000055"): vm > dt -> True
dt = 0.1: vm = CDec("0.1000000000000000055"): dt <= vm -> True
dt = 0.1: vm = CDec("0.1000000000000000055"): vm <= dt -> False
dt = 0.1: vm = CDec("0.1000000000000000055"): dt >= vm -> False
dt = 0.1: vm = CDec("0.1000000000000000055"): vm >= dt -> True
vt = CDate(0.1): vm = CDec("0.1000000000000000055"): vt = vm -> False
vt = CDate(0.1): vm = CDec("0.1000000000000000055"): vm = vt -> False
vt = CDate(0.1): vm = CDec("0.1000000000000000055"): vt <> vm -> True
vt = CDate(0.1): vm = CDec("0.1000000000000000055"): vm <> vt -> True
vt = CDate(0.1): vm = CDec("0.1000000000000000055"): vt < vm -> True
vt = CDate(0.1): vm = CDec("0.1000000000000000055"): vm < vt -> False
vt = CDate(0.1): vm = CDec("0.1000000000000000055"): vt > vm -> False
vt = CDate(0.1): vm = CDec("0.1000000000000000055"): vm > vt -> True
vt = CDate(0.1): vm = CDec("0.1000000000000000055"): vt <= vm -> True
vt = CDate(0.1): vm = CDec("0.1000000000000000055"): vm <= vt -> False
vt = CDate(0.1): vm = CDec("0.1000000000000000055"): vt >= vm -> False
vt = CDate(0.1): vm = CDec("0.1000000000000000055"): vm >= vt -> True
d = 0.1: vm = CDec("0.1000000000000000055"): d = vm -> False
d = 0.1: vm = CDec("0.1000000000000000055"): vm = d -> False
d = 0.1: vm = CDec("0.1000000000000000055"): d <> vm -> True
d = 0.1: vm = CDec("0.1000000000000000055"): vm <> d -> True
d = 0.1: vm = CDec("0.1000000000000000055"): d < vm -> True
d = 0.1: vm = CDec("0.1000000000000000055"): vm < d -> False
d = 0.1: vm = CDec("0.1000000000000000055"): d > vm -> False
d = 0.1: vm = CDec("0.1000000000000000055"): vm > d -> True
d = 0.1: vm = CDec("0.1000000000000000055"): d <= vm -> True
d = 0.1: vm = CDec("0.1000000000000000055"): vm <= d -> False
d = 0.1: vm = CDec("0.1000000000000000055"): d >= vm -> False
d = 0.1: vm = CDec("0.1000000000000000055"): vm >= d -> True
dt = 46378.3: vm = CDec("46378.3"): dt = vm -> True
dt = 46378.3: vm = CDec("46378.3"): vm = dt -> True
dt = 46378.3: vm = CDec("46378.3"): dt <> vm -> False
dt = 46378.3: vm = CDec("46378.3"): vm <> dt -> False
dt = 46378.3: vm = CDec("46378.3"): dt < vm -> False
dt = 46378.3: vm = CDec("46378.3"): vm < dt -> False
dt = 46378.3: vm = CDec("46378.3"): dt > vm -> False
dt = 46378.3: vm = CDec("46378.3"): vm > dt -> False
dt = 46378.3: vm = CDec("46378.3"): dt <= vm -> True
dt = 46378.3: vm = CDec("46378.3"): vm <= dt -> True
dt = 46378.3: vm = CDec("46378.3"): dt >= vm -> True
dt = 46378.3: vm = CDec("46378.3"): vm >= dt -> True
vt = CDate(46378.3): vm = CDec("46378.3"): vt = vm -> True
vt = CDate(46378.3): vm = CDec("46378.3"): vm = vt -> True
vt = CDate(46378.3): vm = CDec("46378.3"): vt <> vm -> False
vt = CDate(46378.3): vm = CDec("46378.3"): vm <> vt -> False
vt = CDate(46378.3): vm = CDec("46378.3"): vt < vm -> False
vt = CDate(46378.3): vm = CDec("46378.3"): vm < vt -> False
vt = CDate(46378.3): vm = CDec("46378.3"): vt > vm -> False
vt = CDate(46378.3): vm = CDec("46378.3"): vm > vt -> False
vt = CDate(46378.3): vm = CDec("46378.3"): vt <= vm -> True
vt = CDate(46378.3): vm = CDec("46378.3"): vm <= vt -> True
vt = CDate(46378.3): vm = CDec("46378.3"): vt >= vm -> True
vt = CDate(46378.3): vm = CDec("46378.3"): vm >= vt -> True
d = 46378.3: vm = CDec("46378.3"): d = vm -> True
d = 46378.3: vm = CDec("46378.3"): vm = d -> True
d = 46378.3: vm = CDec("46378.3"): d <> vm -> False
d = 46378.3: vm = CDec("46378.3"): vm <> d -> False
d = 46378.3: vm = CDec("46378.3"): d < vm -> False
d = 46378.3: vm = CDec("46378.3"): vm < d -> False
d = 46378.3: vm = CDec("46378.3"): d > vm -> False
d = 46378.3: vm = CDec("46378.3"): vm > d -> False
d = 46378.3: vm = CDec("46378.3"): d <= vm -> True
d = 46378.3: vm = CDec("46378.3"): vm <= d -> True
d = 46378.3: vm = CDec("46378.3"): d >= vm -> True
d = 46378.3: vm = CDec("46378.3"): vm >= d -> True
dt = 1 / 3: d = 1 / 3: dt = d -> True
dt = 1 / 3: d = 1 / 3: d = dt -> True
dt = 1 / 3: d = 1 / 3: dt <> d -> False
dt = 1 / 3: d = 1 / 3: d <> dt -> False
dt = 1 / 3: d = 1 / 3: dt < d -> False
dt = 1 / 3: d = 1 / 3: d < dt -> False
dt = 1 / 3: d = 1 / 3: dt > d -> False
dt = 1 / 3: d = 1 / 3: d > dt -> False
dt = 1 / 3: d = 1 / 3: dt <= d -> True
dt = 1 / 3: d = 1 / 3: d <= dt -> True
dt = 1 / 3: d = 1 / 3: dt >= d -> True
dt = 1 / 3: d = 1 / 3: d >= dt -> True
vt = CDate(1 / 3): vd = 1 / 3: vt = vd -> True
vt = CDate(1 / 3): vd = 1 / 3: vd = vt -> True
vt = CDate(1 / 3): vd = 1 / 3: vt <> vd -> False
vt = CDate(1 / 3): vd = 1 / 3: vd <> vt -> False
vt = CDate(1 / 3): vd = 1 / 3: vt < vd -> False
vt = CDate(1 / 3): vd = 1 / 3: vd < vt -> False
vt = CDate(1 / 3): vd = 1 / 3: vt > vd -> False
vt = CDate(1 / 3): vd = 1 / 3: vd > vt -> False
vt = CDate(1 / 3): vd = 1 / 3: vt <= vd -> True
vt = CDate(1 / 3): vd = 1 / 3: vd <= vt -> True
vt = CDate(1 / 3): vd = 1 / 3: vt >= vd -> True
vt = CDate(1 / 3): vd = 1 / 3: vd >= vt -> True
dt = 1 / 3: vt = CDate(1 / 3): dt = vt -> True
dt = 1 / 3: vt = CDate(1 / 3): vt = dt -> True
dt = 1 / 3: vt = CDate(1 / 3): dt <> vt -> False
dt = 1 / 3: vt = CDate(1 / 3): vt <> dt -> False
dt = 1 / 3: vt = CDate(1 / 3): dt < vt -> False
dt = 1 / 3: vt = CDate(1 / 3): vt < dt -> False
dt = 1 / 3: vt = CDate(1 / 3): dt > vt -> False
dt = 1 / 3: vt = CDate(1 / 3): vt > dt -> False
dt = 1 / 3: vt = CDate(1 / 3): dt <= vt -> True
dt = 1 / 3: vt = CDate(1 / 3): vt <= dt -> True
dt = 1 / 3: vt = CDate(1 / 3): dt >= vt -> True
dt = 1 / 3: vt = CDate(1 / 3): vt >= dt -> True
dt = 37623.25: d = 37623.25: dt = d -> True
dt = 37623.25: d = 37623.25: d = dt -> True
dt = 37623.25: d = 37623.25: dt <> d -> False
dt = 37623.25: d = 37623.25: d <> dt -> False
dt = 37623.25: d = 37623.25: dt < d -> False
dt = 37623.25: d = 37623.25: d < dt -> False
dt = 37623.25: d = 37623.25: dt > d -> False
dt = 37623.25: d = 37623.25: d > dt -> False
dt = 37623.25: d = 37623.25: dt <= d -> True
dt = 37623.25: d = 37623.25: d <= dt -> True
dt = 37623.25: d = 37623.25: dt >= d -> True
dt = 37623.25: d = 37623.25: d >= dt -> True
vt = CDate(37623.25): vd = 37623.25: vt = vd -> True
vt = CDate(37623.25): vd = 37623.25: vd = vt -> True
vt = CDate(37623.25): vd = 37623.25: vt <> vd -> False
vt = CDate(37623.25): vd = 37623.25: vd <> vt -> False
vt = CDate(37623.25): vd = 37623.25: vt < vd -> False
vt = CDate(37623.25): vd = 37623.25: vd < vt -> False
vt = CDate(37623.25): vd = 37623.25: vt > vd -> False
vt = CDate(37623.25): vd = 37623.25: vd > vt -> False
vt = CDate(37623.25): vd = 37623.25: vt <= vd -> True
vt = CDate(37623.25): vd = 37623.25: vd <= vt -> True
vt = CDate(37623.25): vd = 37623.25: vt >= vd -> True
vt = CDate(37623.25): vd = 37623.25: vd >= vt -> True
dt = 37623.25: vt = CDate(37623.25): dt = vt -> True
dt = 37623.25: vt = CDate(37623.25): vt = dt -> True
dt = 37623.25: vt = CDate(37623.25): dt <> vt -> False
dt = 37623.25: vt = CDate(37623.25): vt <> dt -> False
dt = 37623.25: vt = CDate(37623.25): dt < vt -> False
dt = 37623.25: vt = CDate(37623.25): vt < dt -> False
dt = 37623.25: vt = CDate(37623.25): dt > vt -> False
dt = 37623.25: vt = CDate(37623.25): vt > dt -> False
dt = 37623.25: vt = CDate(37623.25): dt <= vt -> True
dt = 37623.25: vt = CDate(37623.25): vt <= dt -> True
dt = 37623.25: vt = CDate(37623.25): dt >= vt -> True
dt = 37623.25: vt = CDate(37623.25): vt >= dt -> True
dt = 1.0000001: d = 1: dt = d -> False
dt = 1.0000001: d = 1: d = dt -> False
dt = 1.0000001: d = 1: dt <> d -> True
dt = 1.0000001: d = 1: d <> dt -> True
dt = 1.0000001: d = 1: dt < d -> False
dt = 1.0000001: d = 1: d < dt -> True
dt = 1.0000001: d = 1: dt > d -> True
dt = 1.0000001: d = 1: d > dt -> False
dt = 1.0000001: d = 1: dt <= d -> False
dt = 1.0000001: d = 1: d <= dt -> True
dt = 1.0000001: d = 1: dt >= d -> True
dt = 1.0000001: d = 1: d >= dt -> False
vt = CDate(1.0000001): vd = 1: vt = vd -> False
vt = CDate(1.0000001): vd = 1: vd = vt -> False
vt = CDate(1.0000001): vd = 1: vt <> vd -> True
vt = CDate(1.0000001): vd = 1: vd <> vt -> True
vt = CDate(1.0000001): vd = 1: vt < vd -> False
vt = CDate(1.0000001): vd = 1: vd < vt -> True
vt = CDate(1.0000001): vd = 1: vt > vd -> True
vt = CDate(1.0000001): vd = 1: vd > vt -> False
vt = CDate(1.0000001): vd = 1: vt <= vd -> False
vt = CDate(1.0000001): vd = 1: vd <= vt -> True
vt = CDate(1.0000001): vd = 1: vt >= vd -> True
vt = CDate(1.0000001): vd = 1: vd >= vt -> False
dt = 1.0000001: vt = CDate(1): dt = vt -> False
dt = 1.0000001: vt = CDate(1): vt = dt -> False
dt = 1.0000001: vt = CDate(1): dt <> vt -> True
dt = 1.0000001: vt = CDate(1): vt <> dt -> True
dt = 1.0000001: vt = CDate(1): dt < vt -> False
dt = 1.0000001: vt = CDate(1): vt < dt -> True
dt = 1.0000001: vt = CDate(1): dt > vt -> True
dt = 1.0000001: vt = CDate(1): vt > dt -> False
dt = 1.0000001: vt = CDate(1): dt <= vt -> False
dt = 1.0000001: vt = CDate(1): vt <= dt -> True
dt = 1.0000001: vt = CDate(1): dt >= vt -> True
dt = 1.0000001: vt = CDate(1): vt >= dt -> False
dt = 46378.3: d = 46378.30000001: dt = d -> False
dt = 46378.3: d = 46378.30000001: d = dt -> False
dt = 46378.3: d = 46378.30000001: dt <> d -> True
dt = 46378.3: d = 46378.30000001: d <> dt -> True
dt = 46378.3: d = 46378.30000001: dt < d -> True
dt = 46378.3: d = 46378.30000001: d < dt -> False
dt = 46378.3: d = 46378.30000001: dt > d -> False
dt = 46378.3: d = 46378.30000001: d > dt -> True
dt = 46378.3: d = 46378.30000001: dt <= d -> True
dt = 46378.3: d = 46378.30000001: d <= dt -> False
dt = 46378.3: d = 46378.30000001: dt >= d -> False
dt = 46378.3: d = 46378.30000001: d >= dt -> True
vt = CDate(46378.3): vd = 46378.30000001: vt = vd -> False
vt = CDate(46378.3): vd = 46378.30000001: vd = vt -> False
vt = CDate(46378.3): vd = 46378.30000001: vt <> vd -> True
vt = CDate(46378.3): vd = 46378.30000001: vd <> vt -> True
vt = CDate(46378.3): vd = 46378.30000001: vt < vd -> True
vt = CDate(46378.3): vd = 46378.30000001: vd < vt -> False
vt = CDate(46378.3): vd = 46378.30000001: vt > vd -> False
vt = CDate(46378.3): vd = 46378.30000001: vd > vt -> True
vt = CDate(46378.3): vd = 46378.30000001: vt <= vd -> True
vt = CDate(46378.3): vd = 46378.30000001: vd <= vt -> False
vt = CDate(46378.3): vd = 46378.30000001: vt >= vd -> False
vt = CDate(46378.3): vd = 46378.30000001: vd >= vt -> True
dt = 46378.3: vt = CDate(46378.30000001): dt = vt -> False
dt = 46378.3: vt = CDate(46378.30000001): vt = dt -> False
dt = 46378.3: vt = CDate(46378.30000001): dt <> vt -> True
dt = 46378.3: vt = CDate(46378.30000001): vt <> dt -> True
dt = 46378.3: vt = CDate(46378.30000001): dt < vt -> True
dt = 46378.3: vt = CDate(46378.30000001): vt < dt -> False
dt = 46378.3: vt = CDate(46378.30000001): dt > vt -> False
dt = 46378.3: vt = CDate(46378.30000001): vt > dt -> True
dt = 46378.3: vt = CDate(46378.30000001): dt <= vt -> True
dt = 46378.3: vt = CDate(46378.30000001): vt <= dt -> False
dt = 46378.3: vt = CDate(46378.30000001): dt >= vt -> False
dt = 46378.3: vt = CDate(46378.30000001): vt >= dt -> True
dt = 0.00000001: d = 0: dt = d -> False
dt = 0.00000001: d = 0: d = dt -> False
dt = 0.00000001: d = 0: dt <> d -> True
dt = 0.00000001: d = 0: d <> dt -> True
dt = 0.00000001: d = 0: dt < d -> False
dt = 0.00000001: d = 0: d < dt -> True
dt = 0.00000001: d = 0: dt > d -> True
dt = 0.00000001: d = 0: d > dt -> False
dt = 0.00000001: d = 0: dt <= d -> False
dt = 0.00000001: d = 0: d <= dt -> True
dt = 0.00000001: d = 0: dt >= d -> True
dt = 0.00000001: d = 0: d >= dt -> False
vt = CDate(0.00000001): vd = 0: vt = vd -> False
vt = CDate(0.00000001): vd = 0: vd = vt -> False
vt = CDate(0.00000001): vd = 0: vt <> vd -> True
vt = CDate(0.00000001): vd = 0: vd <> vt -> True
vt = CDate(0.00000001): vd = 0: vt < vd -> False
vt = CDate(0.00000001): vd = 0: vd < vt -> True
vt = CDate(0.00000001): vd = 0: vt > vd -> True
vt = CDate(0.00000001): vd = 0: vd > vt -> False
vt = CDate(0.00000001): vd = 0: vt <= vd -> False
vt = CDate(0.00000001): vd = 0: vd <= vt -> True
vt = CDate(0.00000001): vd = 0: vt >= vd -> True
vt = CDate(0.00000001): vd = 0: vd >= vt -> False
dt = 0.00000001: vt = CDate(0): dt = vt -> False
dt = 0.00000001: vt = CDate(0): vt = dt -> False
dt = 0.00000001: vt = CDate(0): dt <> vt -> True
dt = 0.00000001: vt = CDate(0): vt <> dt -> True
dt = 0.00000001: vt = CDate(0): dt < vt -> False
dt = 0.00000001: vt = CDate(0): vt < dt -> True
dt = 0.00000001: vt = CDate(0): dt > vt -> True
dt = 0.00000001: vt = CDate(0): vt > dt -> False
dt = 0.00000001: vt = CDate(0): dt <= vt -> False
dt = 0.00000001: vt = CDate(0): vt <= dt -> True
dt = 0.00000001: vt = CDate(0): dt >= vt -> True
dt = 0.00000001: vt = CDate(0): vt >= dt -> False
dt = 0.5: dt = i -> False
dt = 0.5: dt < i -> True
vt = CDate(0.5): vt = i -> False
vt = CDate(0.5): i < vt -> False
dt = 0.5: dt = vi -> False
dt = 0.5: dt < vi -> True
vt = CDate(0.5): vt = vi -> False
vt = CDate(0.5): vi < vt -> False
dt = 0.5: dt = g -> False
dt = 0.5: dt < g -> True
vt = CDate(0.5): vt = g -> False
vt = CDate(0.5): g < vt -> False
dt = 0.5: dt = b -> False
dt = 0.5: dt < b -> True
vt = CDate(0.5): vt = b -> False
vt = CDate(0.5): b < vt -> False
dt = 0.5: dt = o -> False
dt = 0.5: dt < o -> False
vt = CDate(0.5): vt = o -> False
vt = CDate(0.5): o < vt -> True
dt = 0.5: dt = vo -> False
dt = 0.5: dt < vo -> False
vt = CDate(0.5): vt = vo -> False
vt = CDate(0.5): vo < vt -> True
dt = 0.5: dt = ve -> False
dt = 0.5: dt < ve -> False
vt = CDate(0.5): vt = ve -> False
vt = CDate(0.5): ve < vt -> True
dt = 0.5: dt = 0 -> False
dt = 0.5: dt < 0 -> False
vt = CDate(0.5): vt = 0 -> False
vt = CDate(0.5): 0 < vt -> True
dt = 0.5: dt = 0& -> False
dt = 0.5: dt < 0& -> False
vt = CDate(0.5): vt = 0& -> False
vt = CDate(0.5): 0& < vt -> True
dt = 0.5: dt = -1 -> False
dt = 0.5: dt < -1 -> False
vt = CDate(0.5): vt = -1 -> False
vt = CDate(0.5): -1 < vt -> True
dt = 0.5: dt = True -> False
dt = 0.5: dt < True -> False
vt = CDate(0.5): vt = True -> False
vt = CDate(0.5): True < vt -> True
dt = 0.5: dt = False -> False
dt = 0.5: dt < False -> False
vt = CDate(0.5): vt = False -> False
vt = CDate(0.5): False < vt -> True
dt = 0.5: dt = Empty -> False
dt = 0.5: dt < Empty -> False
vt = CDate(0.5): vt = Empty -> False
vt = CDate(0.5): Empty < vt -> True
dt = 0.5: dt = 7 -> False
dt = 0.5: dt < 7 -> True
vt = CDate(0.5): vt = 7 -> False
vt = CDate(0.5): 7 < vt -> False
dt = -0.5: dt = i -> False
dt = -0.5: dt < i -> True
vt = CDate(-0.5): vt = i -> False
vt = CDate(-0.5): i < vt -> False
dt = -0.5: dt = vi -> False
dt = -0.5: dt < vi -> True
vt = CDate(-0.5): vt = vi -> False
vt = CDate(-0.5): vi < vt -> False
dt = -0.5: dt = g -> False
dt = -0.5: dt < g -> True
vt = CDate(-0.5): vt = g -> False
vt = CDate(-0.5): g < vt -> False
dt = -0.5: dt = b -> False
dt = -0.5: dt < b -> True
vt = CDate(-0.5): vt = b -> False
vt = CDate(-0.5): b < vt -> False
dt = -0.5: dt = o -> False
dt = -0.5: dt < o -> False
vt = CDate(-0.5): vt = o -> False
vt = CDate(-0.5): o < vt -> True
dt = -0.5: dt = vo -> False
dt = -0.5: dt < vo -> False
vt = CDate(-0.5): vt = vo -> False
vt = CDate(-0.5): vo < vt -> True
dt = -0.5: dt = ve -> False
dt = -0.5: dt < ve -> True
vt = CDate(-0.5): vt = ve -> False
vt = CDate(-0.5): ve < vt -> False
dt = -0.5: dt = 0 -> False
dt = -0.5: dt < 0 -> True
vt = CDate(-0.5): vt = 0 -> False
vt = CDate(-0.5): 0 < vt -> False
dt = -0.5: dt = 0& -> False
dt = -0.5: dt < 0& -> True
vt = CDate(-0.5): vt = 0& -> False
vt = CDate(-0.5): 0& < vt -> False
dt = -0.5: dt = -1 -> False
dt = -0.5: dt < -1 -> False
vt = CDate(-0.5): vt = -1 -> False
vt = CDate(-0.5): -1 < vt -> True
dt = -0.5: dt = True -> False
dt = -0.5: dt < True -> False
vt = CDate(-0.5): vt = True -> False
vt = CDate(-0.5): True < vt -> True
dt = -0.5: dt = False -> False
dt = -0.5: dt < False -> True
vt = CDate(-0.5): vt = False -> False
vt = CDate(-0.5): False < vt -> False
dt = -0.5: dt = Empty -> False
dt = -0.5: dt < Empty -> True
vt = CDate(-0.5): vt = Empty -> False
vt = CDate(-0.5): Empty < vt -> False
dt = -0.5: dt = 7 -> False
dt = -0.5: dt < 7 -> True
vt = CDate(-0.5): vt = 7 -> False
vt = CDate(-0.5): 7 < vt -> False
dt = 0.00001: dt = i -> False
dt = 0.00001: dt < i -> True
vt = CDate(0.00001): vt = i -> False
vt = CDate(0.00001): i < vt -> False
dt = 0.00001: dt = vi -> False
dt = 0.00001: dt < vi -> True
vt = CDate(0.00001): vt = vi -> False
vt = CDate(0.00001): vi < vt -> False
dt = 0.00001: dt = g -> False
dt = 0.00001: dt < g -> True
vt = CDate(0.00001): vt = g -> False
vt = CDate(0.00001): g < vt -> False
dt = 0.00001: dt = b -> False
dt = 0.00001: dt < b -> True
vt = CDate(0.00001): vt = b -> False
vt = CDate(0.00001): b < vt -> False
dt = 0.00001: dt = o -> False
dt = 0.00001: dt < o -> False
vt = CDate(0.00001): vt = o -> False
vt = CDate(0.00001): o < vt -> True
dt = 0.00001: dt = vo -> False
dt = 0.00001: dt < vo -> False
vt = CDate(0.00001): vt = vo -> False
vt = CDate(0.00001): vo < vt -> True
dt = 0.00001: dt = ve -> False
dt = 0.00001: dt < ve -> False
vt = CDate(0.00001): vt = ve -> False
vt = CDate(0.00001): ve < vt -> True
dt = 0.00001: dt = 0 -> False
dt = 0.00001: dt < 0 -> False
vt = CDate(0.00001): vt = 0 -> False
vt = CDate(0.00001): 0 < vt -> True
dt = 0.00001: dt = 0& -> False
dt = 0.00001: dt < 0& -> False
vt = CDate(0.00001): vt = 0& -> False
vt = CDate(0.00001): 0& < vt -> True
dt = 0.00001: dt = -1 -> False
dt = 0.00001: dt < -1 -> False
vt = CDate(0.00001): vt = -1 -> False
vt = CDate(0.00001): -1 < vt -> True
dt = 0.00001: dt = True -> False
dt = 0.00001: dt < True -> False
vt = CDate(0.00001): vt = True -> False
vt = CDate(0.00001): True < vt -> True
dt = 0.00001: dt = False -> False
dt = 0.00001: dt < False -> False
vt = CDate(0.00001): vt = False -> False
vt = CDate(0.00001): False < vt -> True
dt = 0.00001: dt = Empty -> False
dt = 0.00001: dt < Empty -> False
vt = CDate(0.00001): vt = Empty -> False
vt = CDate(0.00001): Empty < vt -> True
dt = 0.00001: dt = 7 -> False
dt = 0.00001: dt < 7 -> True
vt = CDate(0.00001): vt = 7 -> False
vt = CDate(0.00001): 7 < vt -> False
dt = 7: dt = i -> True
dt = 7: dt < i -> False
vt = CDate(7): vt = i -> True
vt = CDate(7): i < vt -> False
dt = 7: dt = vi -> True
dt = 7: dt < vi -> False
vt = CDate(7): vt = vi -> True
vt = CDate(7): vi < vt -> False
dt = 7: dt = g -> False
dt = 7: dt < g -> True
vt = CDate(7): vt = g -> False
vt = CDate(7): g < vt -> False
dt = 7: dt = b -> False
dt = 7: dt < b -> True
vt = CDate(7): vt = b -> False
vt = CDate(7): b < vt -> False
dt = 7: dt = o -> False
dt = 7: dt < o -> False
vt = CDate(7): vt = o -> False
vt = CDate(7): o < vt -> True
dt = 7: dt = vo -> False
dt = 7: dt < vo -> False
vt = CDate(7): vt = vo -> False
vt = CDate(7): vo < vt -> True
dt = 7: dt = ve -> False
dt = 7: dt < ve -> False
vt = CDate(7): vt = ve -> False
vt = CDate(7): ve < vt -> True
dt = 7: dt = 0 -> False
dt = 7: dt < 0 -> False
vt = CDate(7): vt = 0 -> False
vt = CDate(7): 0 < vt -> True
dt = 7: dt = 0& -> False
dt = 7: dt < 0& -> False
vt = CDate(7): vt = 0& -> False
vt = CDate(7): 0& < vt -> True
dt = 7: dt = -1 -> False
dt = 7: dt < -1 -> False
vt = CDate(7): vt = -1 -> False
vt = CDate(7): -1 < vt -> True
dt = 7: dt = True -> False
dt = 7: dt < True -> False
vt = CDate(7): vt = True -> False
vt = CDate(7): True < vt -> True
dt = 7: dt = False -> False
dt = 7: dt < False -> False
vt = CDate(7): vt = False -> False
vt = CDate(7): False < vt -> True
dt = 7: dt = Empty -> False
dt = 7: dt < Empty -> False
vt = CDate(7): vt = Empty -> False
vt = CDate(7): Empty < vt -> True
dt = 7: dt = 7 -> True
dt = 7: dt < 7 -> False
vt = CDate(7): vt = 7 -> True
vt = CDate(7): 7 < vt -> False
dt = -1: dt = i -> False
dt = -1: dt < i -> True
vt = CDate(-1): vt = i -> False
vt = CDate(-1): i < vt -> False
dt = -1: dt = vi -> False
dt = -1: dt < vi -> True
vt = CDate(-1): vt = vi -> False
vt = CDate(-1): vi < vt -> False
dt = -1: dt = g -> False
dt = -1: dt < g -> True
vt = CDate(-1): vt = g -> False
vt = CDate(-1): g < vt -> False
dt = -1: dt = b -> False
dt = -1: dt < b -> True
vt = CDate(-1): vt = b -> False
vt = CDate(-1): b < vt -> False
dt = -1: dt = o -> True
dt = -1: dt < o -> False
vt = CDate(-1): vt = o -> True
vt = CDate(-1): o < vt -> False
dt = -1: dt = vo -> True
dt = -1: dt < vo -> False
vt = CDate(-1): vt = vo -> True
vt = CDate(-1): vo < vt -> False
dt = -1: dt = ve -> False
dt = -1: dt < ve -> True
vt = CDate(-1): vt = ve -> False
vt = CDate(-1): ve < vt -> False
dt = -1: dt = 0 -> False
dt = -1: dt < 0 -> True
vt = CDate(-1): vt = 0 -> False
vt = CDate(-1): 0 < vt -> False
dt = -1: dt = 0& -> False
dt = -1: dt < 0& -> True
vt = CDate(-1): vt = 0& -> False
vt = CDate(-1): 0& < vt -> False
dt = -1: dt = -1 -> True
dt = -1: dt < -1 -> False
vt = CDate(-1): vt = -1 -> True
vt = CDate(-1): -1 < vt -> False
dt = -1: dt = True -> True
dt = -1: dt < True -> False
vt = CDate(-1): vt = True -> True
vt = CDate(-1): True < vt -> False
dt = -1: dt = False -> False
dt = -1: dt < False -> True
vt = CDate(-1): vt = False -> False
vt = CDate(-1): False < vt -> False
dt = -1: dt = Empty -> False
dt = -1: dt < Empty -> True
vt = CDate(-1): vt = Empty -> False
vt = CDate(-1): Empty < vt -> False
dt = -1: dt = 7 -> False
dt = -1: dt < 7 -> True
vt = CDate(-1): vt = 7 -> False
vt = CDate(-1): 7 < vt -> False
dt = -1.25: dt = i -> False
dt = -1.25: dt < i -> True
vt = CDate(-1.25): vt = i -> False
vt = CDate(-1.25): i < vt -> False
dt = -1.25: dt = vi -> False
dt = -1.25: dt < vi -> True
vt = CDate(-1.25): vt = vi -> False
vt = CDate(-1.25): vi < vt -> False
dt = -1.25: dt = g -> False
dt = -1.25: dt < g -> True
vt = CDate(-1.25): vt = g -> False
vt = CDate(-1.25): g < vt -> False
dt = -1.25: dt = b -> False
dt = -1.25: dt < b -> True
vt = CDate(-1.25): vt = b -> False
vt = CDate(-1.25): b < vt -> False
dt = -1.25: dt = o -> False
dt = -1.25: dt < o -> True
vt = CDate(-1.25): vt = o -> False
vt = CDate(-1.25): o < vt -> False
dt = -1.25: dt = vo -> False
dt = -1.25: dt < vo -> True
vt = CDate(-1.25): vt = vo -> False
vt = CDate(-1.25): vo < vt -> False
dt = -1.25: dt = ve -> False
dt = -1.25: dt < ve -> True
vt = CDate(-1.25): vt = ve -> False
vt = CDate(-1.25): ve < vt -> False
dt = -1.25: dt = 0 -> False
dt = -1.25: dt < 0 -> True
vt = CDate(-1.25): vt = 0 -> False
vt = CDate(-1.25): 0 < vt -> False
dt = -1.25: dt = 0& -> False
dt = -1.25: dt < 0& -> True
vt = CDate(-1.25): vt = 0& -> False
vt = CDate(-1.25): 0& < vt -> False
dt = -1.25: dt = -1 -> False
dt = -1.25: dt < -1 -> True
vt = CDate(-1.25): vt = -1 -> False
vt = CDate(-1.25): -1 < vt -> False
dt = -1.25: dt = True -> False
dt = -1.25: dt < True -> True
vt = CDate(-1.25): vt = True -> False
vt = CDate(-1.25): True < vt -> False
dt = -1.25: dt = False -> False
dt = -1.25: dt < False -> True
vt = CDate(-1.25): vt = False -> False
vt = CDate(-1.25): False < vt -> False
dt = -1.25: dt = Empty -> False
dt = -1.25: dt < Empty -> True
vt = CDate(-1.25): vt = Empty -> False
vt = CDate(-1.25): Empty < vt -> False
dt = -1.25: dt = 7 -> False
dt = -1.25: dt < 7 -> True
vt = CDate(-1.25): vt = 7 -> False
vt = CDate(-1.25): 7 < vt -> False
dt = 200: dt = i -> False
dt = 200: dt < i -> False
vt = CDate(200): vt = i -> False
vt = CDate(200): i < vt -> True
dt = 200: dt = vi -> False
dt = 200: dt < vi -> False
vt = CDate(200): vt = vi -> False
vt = CDate(200): vi < vt -> True
dt = 200: dt = g -> False
dt = 200: dt < g -> True
vt = CDate(200): vt = g -> False
vt = CDate(200): g < vt -> False
dt = 200: dt = b -> True
dt = 200: dt < b -> False
vt = CDate(200): vt = b -> True
vt = CDate(200): b < vt -> False
dt = 200: dt = o -> False
dt = 200: dt < o -> False
vt = CDate(200): vt = o -> False
vt = CDate(200): o < vt -> True
dt = 200: dt = vo -> False
dt = 200: dt < vo -> False
vt = CDate(200): vt = vo -> False
vt = CDate(200): vo < vt -> True
dt = 200: dt = ve -> False
dt = 200: dt < ve -> False
vt = CDate(200): vt = ve -> False
vt = CDate(200): ve < vt -> True
dt = 200: dt = 0 -> False
dt = 200: dt < 0 -> False
vt = CDate(200): vt = 0 -> False
vt = CDate(200): 0 < vt -> True
dt = 200: dt = 0& -> False
dt = 200: dt < 0& -> False
vt = CDate(200): vt = 0& -> False
vt = CDate(200): 0& < vt -> True
dt = 200: dt = -1 -> False
dt = 200: dt < -1 -> False
vt = CDate(200): vt = -1 -> False
vt = CDate(200): -1 < vt -> True
dt = 200: dt = True -> False
dt = 200: dt < True -> False
vt = CDate(200): vt = True -> False
vt = CDate(200): True < vt -> True
dt = 200: dt = False -> False
dt = 200: dt < False -> False
vt = CDate(200): vt = False -> False
vt = CDate(200): False < vt -> True
dt = 200: dt = Empty -> False
dt = 200: dt < Empty -> False
vt = CDate(200): vt = Empty -> False
vt = CDate(200): Empty < vt -> True
dt = 200: dt = 7 -> False
dt = 200: dt < 7 -> False
vt = CDate(200): vt = 7 -> False
vt = CDate(200): 7 < vt -> True
dt = 46378.5: dt = i -> False
dt = 46378.5: dt < i -> False
vt = CDate(46378.5): vt = i -> False
vt = CDate(46378.5): i < vt -> True
dt = 46378.5: dt = vi -> False
dt = 46378.5: dt < vi -> False
vt = CDate(46378.5): vt = vi -> False
vt = CDate(46378.5): vi < vt -> True
dt = 46378.5: dt = g -> False
dt = 46378.5: dt < g -> True
vt = CDate(46378.5): vt = g -> False
vt = CDate(46378.5): g < vt -> False
dt = 46378.5: dt = b -> False
dt = 46378.5: dt < b -> False
vt = CDate(46378.5): vt = b -> False
vt = CDate(46378.5): b < vt -> True
dt = 46378.5: dt = o -> False
dt = 46378.5: dt < o -> False
vt = CDate(46378.5): vt = o -> False
vt = CDate(46378.5): o < vt -> True
dt = 46378.5: dt = vo -> False
dt = 46378.5: dt < vo -> False
vt = CDate(46378.5): vt = vo -> False
vt = CDate(46378.5): vo < vt -> True
dt = 46378.5: dt = ve -> False
dt = 46378.5: dt < ve -> False
vt = CDate(46378.5): vt = ve -> False
vt = CDate(46378.5): ve < vt -> True
dt = 46378.5: dt = 0 -> False
dt = 46378.5: dt < 0 -> False
vt = CDate(46378.5): vt = 0 -> False
vt = CDate(46378.5): 0 < vt -> True
dt = 46378.5: dt = 0& -> False
dt = 46378.5: dt < 0& -> False
vt = CDate(46378.5): vt = 0& -> False
vt = CDate(46378.5): 0& < vt -> True
dt = 46378.5: dt = -1 -> False
dt = 46378.5: dt < -1 -> False
vt = CDate(46378.5): vt = -1 -> False
vt = CDate(46378.5): -1 < vt -> True
dt = 46378.5: dt = True -> False
dt = 46378.5: dt < True -> False
vt = CDate(46378.5): vt = True -> False
vt = CDate(46378.5): True < vt -> True
dt = 46378.5: dt = False -> False
dt = 46378.5: dt < False -> False
vt = CDate(46378.5): vt = False -> False
vt = CDate(46378.5): False < vt -> True
dt = 46378.5: dt = Empty -> False
dt = 46378.5: dt < Empty -> False
vt = CDate(46378.5): vt = Empty -> False
vt = CDate(46378.5): Empty < vt -> True
dt = 46378.5: dt = 7 -> False
dt = 46378.5: dt < 7 -> False
vt = CDate(46378.5): vt = 7 -> False
vt = CDate(46378.5): 7 < vt -> True
dt = 0: dt = i -> False
dt = 0: dt < i -> True
vt = CDate(0): vt = i -> False
vt = CDate(0): i < vt -> False
dt = 0: dt = vi -> False
dt = 0: dt < vi -> True
vt = CDate(0): vt = vi -> False
vt = CDate(0): vi < vt -> False
dt = 0: dt = g -> False
dt = 0: dt < g -> True
vt = CDate(0): vt = g -> False
vt = CDate(0): g < vt -> False
dt = 0: dt = b -> False
dt = 0: dt < b -> True
vt = CDate(0): vt = b -> False
vt = CDate(0): b < vt -> False
dt = 0: dt = o -> False
dt = 0: dt < o -> False
vt = CDate(0): vt = o -> False
vt = CDate(0): o < vt -> True
dt = 0: dt = vo -> False
dt = 0: dt < vo -> False
vt = CDate(0): vt = vo -> False
vt = CDate(0): vo < vt -> True
dt = 0: dt = ve -> True
dt = 0: dt < ve -> False
vt = CDate(0): vt = ve -> True
vt = CDate(0): ve < vt -> False
dt = 0: dt = 0 -> True
dt = 0: dt < 0 -> False
vt = CDate(0): vt = 0 -> True
vt = CDate(0): 0 < vt -> False
dt = 0: dt = 0& -> True
dt = 0: dt < 0& -> False
vt = CDate(0): vt = 0& -> True
vt = CDate(0): 0& < vt -> False
dt = 0: dt = -1 -> False
dt = 0: dt < -1 -> False
vt = CDate(0): vt = -1 -> False
vt = CDate(0): -1 < vt -> True
dt = 0: dt = True -> False
dt = 0: dt < True -> False
vt = CDate(0): vt = True -> False
vt = CDate(0): True < vt -> True
dt = 0: dt = False -> True
dt = 0: dt < False -> False
vt = CDate(0): vt = False -> True
vt = CDate(0): False < vt -> False
dt = 0: dt = Empty -> True
dt = 0: dt < Empty -> False
vt = CDate(0): vt = Empty -> True
vt = CDate(0): Empty < vt -> False
dt = 0: dt = 7 -> False
dt = 0: dt < 7 -> True
vt = CDate(0): vt = 7 -> False
vt = CDate(0): 7 < vt -> False
```

#### A stored fraction compared

```text
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: dt = f -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: f = dt -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: dt > f -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: (dt) = f -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: f = (dt) -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: (dt) > f -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: (dt + 0) = f -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: f = (dt + 0) -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: (dt + 0) > f -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: (0 + dt) = f -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: f = (0 + dt) -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: (0 + dt) > f -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: -(-dt) = f -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: f = -(-dt) -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: -(-dt) > f -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: Abs(dt) = f -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: f = Abs(dt) -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: Abs(dt) > f -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: CDate(dt) = f -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: f = CDate(dt) -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: CDate(dt) > f -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: CVDate(dt) = f -> True
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: f = CVDate(dt) -> True
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: CVDate(dt) > f -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: CVar(dt) = f -> True
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: f = CVar(dt) -> True
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: CVar(dt) > f -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: DateAdd("d", 0, dt) = f -> True
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: f = DateAdd("d", 0, dt) -> True
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: DateAdd("d", 0, dt) > f -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: FnD(dt) = f -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: f = FnD(dt) -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: FnD(dt) > f -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: FnV(dt) = f -> True
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: f = FnV(dt) -> True
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: FnV(dt) > f -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: ud.D = f -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: f = ud.D -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: ud.D > f -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: ad(1) = f -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: f = ad(1) -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: ad(1) > f -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: IIf(True, dt, 0) = f -> True
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: f = IIf(True, dt, 0) -> True
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: IIf(True, dt, 0) > f -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: (vt + 0) = f -> True
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: f = (vt + 0) -> True
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: (vt + 0) > f -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: CDate(vt) = f -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: f = CDate(vt) -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: CDate(vt) > f -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: vt = f -> True
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: f = vt -> True
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: vt > f -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: CDate(46378.3) = f -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: f = CDate(46378.3) -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: CDate(46378.3) > f -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: Choose(1, dt) = f -> True
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: f = Choose(1, dt) -> True
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: Choose(1, dt) > f -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: (dt + ve) = f -> True
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: f = (dt + ve) -> True
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: (dt + ve) > f -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: (dt + vi - vi) = f -> True
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: f = (dt + vi - vi) -> True
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: (dt + vi - vi) > f -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: dt = (f) -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: (f) < dt -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: dt = (f + 0) -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: (f + 0) < dt -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: dt = (f * 1) -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: (f * 1) < dt -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: dt = Abs(f) -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: Abs(f) < dt -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: dt = CSng(f) -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: CSng(f) < dt -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: dt = CSng(46378.3) -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: CSng(46378.3) < dt -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: dt = CVar(f) -> True
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: CVar(f) < dt -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: dt = FnS(f) -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: FnS(f) < dt -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: dt = FnV(f) -> True
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: FnV(f) < dt -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: dt = us.F -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: us.F < dt -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: dt = af(1) -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: af(1) < dt -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: dt = -(-f) -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: -(-f) < dt -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: dt = IIf(True, f, 0) -> True
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: IIf(True, f, 0) < dt -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: dt = 46378.3! -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: 46378.3! < dt -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: dt = (vf + 0) -> True
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: (vf + 0) < dt -> False
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: dt = Round(f, 5) -> True
dt = 46378.3: f = 46378.3: vt = dt: vf = f: ud.D = dt: ad(1) = dt: us.F = f: af(1) = f: Round(f, 5) < dt -> False
f = 0.3: vf = f: TimeValue("07:12:00") = f -> True
f = 0.3: vf = f: TimeValue("07:12:00") = vf -> True
f = 0.3: vf = f: TimeValue("07:12:00") = 0.3! -> True
f = 0.3: vf = f: TimeSerial(7, 12, 0) = f -> True
f = 0.3: vf = f: TimeSerial(7, 12, 0) = vf -> True
f = 0.3: vf = f: TimeSerial(7, 12, 0) = 0.3! -> True
f = 0.3: vf = f: #7:12:00 AM# = f -> False
f = 0.3: vf = f: #7:12:00 AM# = vf -> True
f = 0.3: vf = f: #7:12:00 AM# = 0.3! -> False
f = 0.3: vf = f: CDate(0.3) = f -> False
f = 0.3: vf = f: CDate(0.3) = vf -> True
f = 0.3: vf = f: CDate(0.3) = 0.3! -> False
f = 0.3: vf = f: CDate("07:12:00") = f -> False
f = 0.3: vf = f: CDate("07:12:00") = vf -> True
f = 0.3: vf = f: CDate("07:12:00") = 0.3! -> False
f = 0.3: vf = f: KD = f -> False
f = 0.3: vf = f: KD = vf -> True
f = 0.3: vf = f: KD = 0.3! -> False
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: dt = c -> False
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: dt = vc -> True
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: dt = (c + 0) -> False
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: dt = CCur(c) -> False
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: dt = 2.1235@ -> False
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: (dt + 0) = c -> False
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: (dt + 0) = vc -> True
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: (dt + 0) = (c + 0) -> False
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: (dt + 0) = CCur(c) -> False
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: (dt + 0) = 2.1235@ -> False
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: CDate(dt) = c -> False
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: CDate(dt) = vc -> True
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: CDate(dt) = (c + 0) -> False
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: CDate(dt) = CCur(c) -> False
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: CDate(dt) = 2.1235@ -> False
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: FnD(dt) = c -> False
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: FnD(dt) = vc -> True
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: FnD(dt) = (c + 0) -> False
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: FnD(dt) = CCur(c) -> False
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: FnD(dt) = 2.1235@ -> False
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: vt = c -> True
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: vt = vc -> True
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: vt = (c + 0) -> True
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: vt = CCur(c) -> True
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: vt = 2.1235@ -> True
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: (vt + 0) = c -> True
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: (vt + 0) = vc -> True
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: (vt + 0) = (c + 0) -> True
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: (vt + 0) = CCur(c) -> True
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: (vt + 0) = 2.1235@ -> True
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: DateAdd("d", 0, dt) = c -> True
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: DateAdd("d", 0, dt) = vc -> True
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: DateAdd("d", 0, dt) = (c + 0) -> True
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: DateAdd("d", 0, dt) = CCur(c) -> True
dt = 2.12345678: c = 2.1235: vt = dt: vc = c: DateAdd("d", 0, dt) = 2.1235@ -> True
d = 46378.3: f = 46378.3: (d + 0) = f -> True
d = 46378.3: f = 46378.3: FnE(d) = f -> True
d = 46378.3: f = 46378.3: 46378.3 = f -> True
```

#### Len, ChrB, CVDate, Format's digits and Partition

```text
Len(vi) -> L1
Len(ve) -> L0
LenB(ve) -> L0
Len(Module1.g) -> I4
LenB(Module1.g) -> I4
Len(Module1.d) -> I8
LenB(Module1.d) -> I8
Len(Module1.s) -> L4
LenB(Module1.s) -> L8
Len(ud.D) -> I8
LenB(ud.D) -> I8
Len(uo.Inner.F) -> I4
LenB(uo.Inner.F) -> I4
Len(ad(1)) -> I8
LenB(ad(1)) -> I8
Len(af(1)) -> I4
LenB(af(1)) -> I4
Len((g)) -> I4
LenB((g)) -> I4
Len(g&) -> I4
LenB(g&) -> I4
Len(i%) -> I2
LenB(i%) -> I2
ChrB(#1/1/2000#) -> E6
AscB(ChrB(#1/1/2000#)) -> E6
LenB(ChrB(#1/1/2000#)) -> E6
ChrB(Array(65)) -> E13
AscB(ChrB(Array(65))) -> E13
LenB(ChrB(Array(65))) -> E13
ChrB(CDec(65)) -> ''
AscB(ChrB(CDec(65))) -> Y65
LenB(ChrB(CDec(65))) -> L1
ChrB(Empty) -> ''
AscB(ChrB(Empty)) -> Y0
LenB(ChrB(Empty)) -> L1
ChrB(True) -> ''
AscB(ChrB(True)) -> Y255
LenB(ChrB(True)) -> L1
ChrB(65.5) -> ''
AscB(ChrB(65.5)) -> Y66
LenB(ChrB(65.5)) -> L1
ChrB(66.5) -> ''
AscB(ChrB(66.5)) -> Y66
LenB(ChrB(66.5)) -> L1
ChrB("65") -> ''
AscB(ChrB("65")) -> Y65
LenB(ChrB("65")) -> L1
ChrB(CVErr(5)) -> E13
AscB(ChrB(CVErr(5))) -> E13
LenB(ChrB(CVErr(5))) -> E13
ChrB(vi) -> ''
AscB(ChrB(vi)) -> Y7
LenB(ChrB(vi)) -> L1
ChrB(vn) -> E94
AscB(ChrB(vn)) -> E94
LenB(ChrB(vn)) -> E94
ChrB(ve) -> ''
AscB(ChrB(ve)) -> Y0
LenB(ChrB(ve)) -> L1
CVDate(CVErr(5)) -> E13
CDate(CVErr(5)) -> E13
CVDate(Null) -> Null
FormatNumber(1, -3) -> E5
FormatNumber(1, -1) -> '1.00'
FormatNumber(1, -2) -> E5
FormatNumber(1, 99) -> '1.0000000000000000000000000000000000000000000000000000000000...'101
FormatNumber(1, 100) -> '1.0000000000000000000000000000000000000000000000000000000000...'102
FormatNumber(1, 255) -> '1.0000000000000000000000000000000000000000000000000000000000...'257
FormatNumber(1, 256) -> '1.'
FormatNumber(1, , 2) -> E5
FormatNumber(1, , -2) -> '1.00'
FormatNumber(1, , -3) -> E5
FormatNumber(1, , 1) -> E5
FormatNumber(1, , , 2) -> E5
FormatNumber(1, , , -3) -> E5
FormatNumber(1, , , , 2) -> E5
FormatNumber(1, , , , -3) -> E5
FormatCurrency(1, -3) -> E5
FormatCurrency(1, -1) -> '{163}1.00'
FormatCurrency(1, -2) -> E5
FormatCurrency(1, 99) -> '{163}1.000000000000000000000000000000000000000000000000000000000...'102
FormatCurrency(1, 100) -> '{163}1.000000000000000000000000000000000000000000000000000000000...'103
FormatCurrency(1, 255) -> '{163}1.000000000000000000000000000000000000000000000000000000000...'258
FormatCurrency(1, 256) -> E5
FormatCurrency(1, , 2) -> E5
FormatCurrency(1, , -2) -> '{163}1.00'
FormatCurrency(1, , -3) -> E5
FormatCurrency(1, , 1) -> E5
FormatCurrency(1, , , 2) -> E5
FormatCurrency(1, , , -3) -> E5
FormatCurrency(1, , , , 2) -> E5
FormatCurrency(1, , , , -3) -> E5
FormatPercent(1, -3) -> E5
FormatPercent(1, -1) -> '100.00%'
FormatPercent(1, -2) -> E5
FormatPercent(1, 99) -> '100.00000000000000000000000000000000000000000000000000000000...'104
FormatPercent(1, 100) -> '100.00000000000000000000000000000000000000000000000000000000...'105
FormatPercent(1, 255) -> '100.00000000000000000000000000000000000000000000000000000000...'260
FormatPercent(1, 256) -> '100.%'
FormatPercent(1, , 2) -> E5
FormatPercent(1, , -2) -> '100.00%'
FormatPercent(1, , -3) -> E5
FormatPercent(1, , 1) -> E5
FormatPercent(1, , , 2) -> E5
FormatPercent(1, , , -3) -> E5
FormatPercent(1, , , , 2) -> E5
FormatPercent(1, , , , -3) -> E5
Partition(25, 0, Null, 10) -> Null
Partition(25, 0, 100, Null) -> Null
Partition(25, Null, 100, 10) -> Null
Partition(Null, 0, 100, 10) -> Null
True \ "6" -> True
True Mod "6" -> False
False \ "6" -> False
o \ "6" -> True
o Mod "6" -> False
Set co = New Collection: vx = 0: Set vx = co: ChrB(vx) -> E450
vx = CVErr(5): i = vx: i -> E13
vx = CVErr(5): g = vx: g -> E13
vx = CVErr(5): b = vx: b -> E13
vx = CVErr(5): c = vx: c -> E13
vx = CVErr(5): d = vx: d -> E13
vx = CVErr(5): f = vx: f -> E13
vx = CVErr(5): s = vx: s -> E13
vx = CVErr(5): o = vx: o -> E13
vx = CVErr(5): dt = vx: dt -> E13
```
