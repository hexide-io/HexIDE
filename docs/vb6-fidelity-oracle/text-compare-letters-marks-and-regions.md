## Text compare: letters, their marks, and what a region changes (2026-12-28, #5105, `/make`, SP6)

**The question.** The order of single characters under 46 user locales is in `corpus/locale-sort`. Which rule gives the order of whole words, and which strings are equal?

**The probe.** `StrComp(a, b, vbTextCompare)` for 589,258 pairs, under 75 user locales one after another:
- every pair of 546 characters: the upper halves of code pages 1250 to 1254, 1257 and 1258, ASCII, and some letters more;
- `x` + `b` against `y` + `a` and `x` + `a` against `y` + `b` for every pair of 226 small letters, which tells a letter of its own from a letter with a mark;
- each letter beyond ASCII against every two letters, and every two letters against the letters;
- 57,500 pairs of random words from 23 alphabets, and 23,000 with the marks written behind the letters (`NormalizationForm.FormD`).

Then 23,143 pairs on the marks' numbers under four locales, 48,102 pairs with two letters as one under all 258 locales that Windows has a number for, and 1,644 pairs as keys of a Collection and in `Select Case`. The guest runs Windows 10 build 19044 with US English as its own language; `Set-Culture` set the user's locale, and the program printed `GetUserDefaultLCID`. p-code throughout. Native code was run under en-GB, pl-PL, cs-CZ, hu-HU, ru-RU, da-DK, tr-TR and vi-VN, and **gave the same in every pair**.

**The rule was then checked.** Written down as the tables below and applied by a small program, it gave VB6's answer:
- for 61,200 fresh pairs of random words under each of 37 locales: in the words of the locale's own language all but 2 Hungarian, 1 Norwegian and 7 Vietnamese ones;
- for all 149,331 pairs of 547 strings in each of 37 files of `corpus/locale-sort`, and all but one sign in cs-CZ, sk-SK (`İ`), hu-HU and ro-RO (`™`).

### Letters first, then marks

A character comes apart into its letter and its marks. The letters of both strings are compared first. If they're the same, the marks are, from left to right. Then come the hyphen and the apostrophe, as on the page "Option Compare Text".

**Each mark has a number, and a letter's marks add up.** Other numbers would do too; these fit every sum of two marks that was asked:

| U+ | | U+ | | U+ | |
|---|---|---|---|---|---|
| 0301 acute | 12 | 0306 breve | 19 | 030B double acute | 27 |
| 0300 grave | 13 | 0304 macron | 21 | 0309 hook | 55 |
| 0307 dot above | 14 | 0303 tilde | 23 | 031B horn | 70 |
| 0302 circumflex | 16 | 030A ring | 24 | 0323 dot below | 78 |
| 0308 diaeresis | 17 | 0328 ogonek | 25 | 0326 comma below | 81 |
| 030C caron | 18 | 0327 cedilla | 26 | | |

So `e` with U+0301 twice equals `e` with U+030A, and `ø` equals `o` with a grave and a caron. These letters don't come apart and have a number of their own: `ª` `º` `ı` 1, `ғ` 24, `đ` `ħ` 28, `ł` 29, `ø` 31, `ƒ` 56, `ð` 94. `ə` stands after every `e` with one mark up to the ogonek; its number wasn't narrowed down.

**Which strings are equal,** by `StrComp`, `Select Case` under `Option Compare Text`, and as keys of a Collection. The three agreed in every pair under 26 locales:

| Equal | Not equal |
|---|---|
| `Ł` `ł`; `Č` `č`; `Ё` `ё`; `Σ` `σ` `ς` | `l` `ł`; `c` `č`; `е` `ё`; `и` `й`; `ı` `i` |
| one character and its parts: every letter from U+00C0 to U+024F, U+0370 to U+052F and U+1E00 to U+1FFF that comes apart, under en-GB | `ş` `ș` and `ţ` `ț`, but equal under ro-RO |
| `a` with U+0301 and U+0323, in either order; not under vi-VN | `aa` `å`, under da-DK too |
| `ch` `Ch` `CH` | `ch` `cH`, where `ch` is one letter |

**Letters beyond code page 1252, in order.** `ŋ` after `n`, `ŧ` after `t`, and after `z`: `α β γ δ ε ζ η θ ι κ λ μ ν ξ ο π ρ σ τ υ φ χ ψ ω а б в г ґ д ђ е ә є ж з ѕ и і ј к қ л љ м н ң һ њ о ө п р с т ћ у ү ұ ф х ц ч џ ш щ ъ ы ь э ю я ѣ ѳ ѵ`.

### What a region changes

162 of the 258 locales gave en-GB's answers in the short set. **The language decides, not the country:** every pair of locales with the same language agreed, but for Sami in its two countries, and for German's phone book and Spanish's traditional order, which have locales of their own (oracle PR #5255) and weren't run here.

```
pl: a<ą c<ć e<ę l<ł n<ń o<ó s<ś z<ź<ż
cs: c<č h<ch r<ř s<š z<ž | U+0307 4, U+0308 6
sk: a<ä c<č h<ch o<ô r<ř s<š z<ž | U+0307 4, U+0308 6
hu: c<cs d<dz<dzs g<gy l<ly n<ny o<ö=ő s<sz t<ty u<ü=ű z<zs
ro: a<ă<â i<î s<ş~ș t<ţ~ț
hr bs sr: c<č<ć d<dž<đ l<lj n<nj s<š z<ž | U+0306 4, U+030C 6
sl: c<č<ć d<đ s<š<ś z<ž<ź
sq: c<ç d<dh e<ë g<gj l<ll n<nj r<rr s<sh t<th x<ý=ỳ=ŷ=ÿ=xh=Xh z<zh
et: s<š<z<ž v=w<õ<ä<ö<ü
lv: a<ā c<č e<ē g<ģ i<y<ī k<ķ l<ļ n<ņ o<ō r<ŗ s<š u<ū x<ý=ỳ=ŷ=ÿ z<ž
lt: c<č e=ė i=y s<š x<ý=ỳ=ŷ=ÿ z<ž
tr: c<ç g<ğ o<ö s<ş u<ü
az: c<ç e<ə g<ğ h<x k<q o<ö s<ş u<ü
sv fi: y=ű=ü z<å<ä<ö=ő=ø
da nb nn: y=ű=ü z<æ=ä<ø=ö=ő<å=aa
is: a<á d<ð e<é i<í o<ó u<ú y<ý z<þ<æ<ö=ø
es: n<ñ
cy: c<ch d<dd f<ff g<ng l<ll p<ph r<rh t<th
mt: b<ċ f<ġ g<għ h<ħ y<ż
mk: ђ<ѓ ћ<ќ
ru bg: і<й
uk: і<ї<й щ<ь
vi: a<ă<â c<ch d<đ e<ê g<gi i<î k<kh n<ng<nh o<ô<ơ p<ph q<qu t<th<tr u<ư<û | U+0300 3, U+0309 4, U+0303 5, U+0301 6, U+0323 7
br: c<ch
fr: | marks from the end
```

- `l<ł`: a letter of its own, behind `l` with any mark and before the next letter. `v=w`: the same letter, above it with any mark. `ş~ș`: equal. The numbers replace the common ones, on Latin letters.
- **Two letters as one** count as `ch`, `Ch` and `CH`, not as `cH`. A hyphen, an apostrophe or a soft hyphen between them makes them two, and so does a second letter that's one character with a mark. A mark behind the two counts for both together.
- **Hungarian doubles:** `ccs` equals `cscs`, `ddz` equals `dzdz`, `ddzs` equals `dzsdzs`.
- `æ`, `œ`, `ß` and `þ` are two letters, unless the line has them. Where `th` is one letter, `þ` equals it.
- **French compares the marks from the end.** All 15 French locales do, and Occitan and Wolof: `côte` before `coté`.
- **Albanian `xh` and `Xh` aren't equal,** `Xh` and `XH` are.

These have an order of their own too, which isn't written out here: Kazakh, Tatar, Turkmen, Sami, Romansh, Upper Sorbian, Frisian, Hawaiian, Māori, Mapudungun, Syriac, Tamazight, Uyghur. Under ja-JP `\` equals `¥`.

**Oddities.** A letter that a region moves can differ there from its own parts: `ё ї ϊ ϋ ẅ` under cs-CZ and sk-SK, `й ў` under hr-HR and sr-Latn-RS, `ý ŷ ỳ ÿ` under lv-LV, lt-LT and sq-AL, `ñ ŕ ř ŗ` under vi-VN, `ŵ` under sv-SE, `ŵ ẁ ẃ ẅ` under et-EE. Under Hungarian settings `uü`, with the `ü` as two characters, equals `üü`: the doubling takes it for `ü` twice. Under Breton ones `c'h` stands after `ch`.

### Words, as VB6 sorted them

| Region | From the lowest to the highest |
|---|---|
| en-GB | ám < ấm < Ase < Åse < cap < Capek < Čapek < cote < coté < côte < côté < Dvořák < Lodz < lodż < Łódź < Mátra < naive < naïve < Sime < Šime < Ștefan < x < x́ < Zadar < zebra < Žižka < αλφα < άλφα < βήτα < Ω < елка < ёлка < ель < жук < икона < йод < яблоко |
| pl-PL | Adam < Ądam < cud < czas < ćma < dom < ekran < ęsi < lato < Lodz < luty < Łódź < mama < noc < nos < ńo < oset < ósmy < swat < szyna < śnieg < zebra < zupa < źle < żaba |
| cs-CZ | cena < cHodov < citron < cukr < čaj < dort < Edita < Émile < ëx < hora < hrad < chata < Chodov = chodov < ihned < rok < ryba < Řím < sova < šaty < zima < zub < žena |
| sk-SK | anjel < auto < ändern < cena < čaj < hora < chata < ihla < okno < osem < ôsmy < ryba < sova < šaty < zima < žena |
| hu-HU | cél < cukor < csak < dal < duna < dzadzik < dzsem < gép < gumi < gyár < hosszo < hosszszó < hosszú < lakat < liba < lyuk < macska < nap < nulla < nyár < olaj < óra < őr < öröm < ősz < sor < sziget < szoba < tó < túró < tyúk < udvar < űr < üveg < zebra < zöld < zsák |
| ro-RO | apă < avion < ăsta < ânger < bani < iar < inel < în < sat < sută < șase = şase < tare < tuns < țară = ţară |
| hr-HR | cesta < čaj < ćup < dan < dud < džep < đak < lav < luk < ljeto < nos < nula < njega < sat < šal < zima < zub < žaba |
| sl-SI | cesta < čaj < ćup < dan < đak < sat < šal < śal < zima < žaba < źaba |
| sq-AL | cak < çaj < dem < dyl < dhe < elb < ëmbël < fik < gol < gjak < liqen < llamba < nuk < njeri < ruaj < rruga < sot < shi < tani < thi < xixë < xhep < Xhep < zog < zhurmë |
| et-EE | aed < sinine < šokolaad < zebra < žanr < tamm < uus < vana < wana < õun < ära < öö < ööb < ülo |
| lv-LV | acs < ābols < cits < čau < es < ēst < gads < ģimene < iela < yard < īss < jūra < kaķis < ķēde < labs < ļoti < nav < ņemt < sens < šis < ulva < ūdens < zivs < žurka |
| lt-LT | cukrus < čia < ęsa < ėsti < esu < į < ir < yra < iš < jau < sūnus < šuo < zebras < žmogus |
| tr-TR | cam < çam < dal < göl < ğöl < hava < irmak = Irmak < ırmak < İrmak < ok < öküz < su < şu < ulu < ütü < zor |
| az-Latn-AZ | cüt < çay < ev < əl < fil < göz < ğöz < hava < xala < ilan < ırmaq < kitab < qala < lalə < oğul < ördək < su < şam < ulu < üz |
| sv-SE | Mullen < Müller < Mytt < vit < wit < Über < yta < Zorn < ål < Åsa < Ädel < Öman < Østen |
| da-DK | aber < Anna < über < yde < Zorn < Ädel < ære < Ærø < Öman < Øster < Århus < Aarhus < Åse < Aase = aase |
| is-IS | afi < ást < bíll < dagur < ðe < eyja < él < fara < illur < ís < ostur < ósk < tá < upp < úti < yfir < ýsa < zeta < þú < æska < ör < øre |
| es-ES | cana < canto < caña < llama < luz < nube < nz < ñandú < oso |
| cy-GB | cwm < chwarae < da < ddoe < fy < ffa < gwyn < ngwyn < haul < lori < llan < pen < phen < rwyf < rhad < siop < tan < than < uchel |
| mt-MT | bieb < ċar < car < dar < fjur < ġar < gar < għar < hekk < ħobż < iva < xemx < żagħ < zokk |
| mk-MK | гон < дом < ѓон < кола < куќа < лав < ќерка |
| ru-RU | еда < ёлка < ель < игра < икона < йод < кот < ящик |
| uk-UA | гай < галя < ґанок < ива < іва < їжак < йод < мща < мьта < мюта < мяч |
| vi-VN | an < ăn < ân < ba < ca < cúc < cha < da < đa < em < êm < ga < gà < gì < gi < ho < kim < kha < ma < mà < mả < mã < má < mạ = Mạ < nam < nga < nha < ong < ông < ơn < pha < qua < quê < sa < ta < tu < tư < tha < tra |
| fr-FR | cote < côte < coté < côté < élève < élevé < pèche < pêche < péché |

### Searching doesn't follow any of this

`InStr`, `InStrRev`, `Replace`, `Split`, `Filter` and `Like` with text compare go character by character and only ignore case: `č` isn't found in `c` with U+030C, nor `ς` with `σ`. 32,000 searches, the same under all 75 locales but for one thing. **Which of `ß`, `æ`, `œ` and `þ` are found as two letters depends on the exact locale,** by a fixed list:

| Found as two letters | Under |
|---|---|
| all four | de-CH, de-DE, en-AU, en-CA, en-GB, en-NZ, en-US, es-ES, es-MX, fi-FI, fr-BE, fr-CA, fr-CH, fr-FR, it-CH, it-IT, nl-BE, nl-NL, pt-BR, pt-PT, sv-SE |
| `æ`, `œ`, `þ` | de-AT |
| `ß`, `æ`, `œ` | tr-TR |
| `ß`, `œ` | da-DK, is-IS, nb-NO |
| `ß` | cs-CZ, hu-HU, pl-PL, sk-SK |
| none | the other 228, among them de-LU, en-IE, en-ZA, es-AR, fr-LU, ro-RO, ru-RU |

So `InStr(1, "Straße", "ss", 1)` is 5 in Germany and 0 in Austria. `StrComp` finds them equal in both.
