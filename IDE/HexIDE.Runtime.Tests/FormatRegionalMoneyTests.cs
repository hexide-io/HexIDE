using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// What money and figures look like under other people's regional settings (#8680, #7661). Every row is vb6.exe's own answer, taken on
/// Windows 11 (<c>docs/vb6-fidelity-oracle/money-numbers-and-dates-under-thirty-regional-settings.md</c>), with the settings it ran
/// under beside it. The settings are given to the program here, so the rows hold on every system.
/// </summary>
public class FormatRegionalMoneyTests : BaseVBTestFixture
{
    // LOCALE_SCURRENCY, SMONDECIMALSEP, SMONTHOUSANDSEP, SMONGROUPING, ICURRDIGITS, ICURRENCY, INEGCURR, SDECIMAL, STHOUSAND, SGROUPING,
    // IDIGITS, INEGNUMBER, ILZERO: the order they stand in below.
    private static readonly uint[] Settings = [0x14, 0x16, 0x17, 0x18, 0x19, 0x1b, 0x1c, 0x0e, 0x0f, 0x10, 0x11, 0x1010, 0x12];

    private static readonly string[] EnUs = ["$", ".", ",", "3;0", "2", "0", "0", ".", ",", "3;0", "2", "1", "1"];

    // A no-break space is ·, a narrow one ‧ and a right-to-left mark ¶.
    private const string ByLanguage = """
        en-US: $ | . | , | 3;0 | 2 | 0 | 0 | . | , | 3;0 | 2 | 1 | 1
        FormatCurrency(1254.25) => [$1,254.25]
        FormatCurrency(-1254.25) => [($1,254.25)]
        FormatCurrency(-0.001) => [$0.00]
        FormatCurrency(1234567.891) => [$1,234,567.89]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [-$.50]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [($.50)]
        Format$(1254.25, "Currency") => [$1,254.25]
        Format$(-1234567.891, "Currency") => [($1,234,567.89)]
        FormatNumber(-1234567.891) => [-1,234,567.89]
        FormatPercent(-0.256, 1) => [-25.6%]
        Format$(-1254.25, "Standard") => [-1,254.25]
        en-GB: £ | . | , | 3;0 | 2 | 0 | 1 | . | , | 3;0 | 2 | 1 | 1
        FormatCurrency(1254.25) => [£1,254.25]
        FormatCurrency(-1254.25) => [-£1,254.25]
        FormatCurrency(-0.001) => [£0.00]
        FormatCurrency(1234567.891) => [£1,234,567.89]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [-£.50]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(£.50)]
        Format$(1254.25, "Currency") => [£1,254.25]
        Format$(-1234567.891, "Currency") => [-£1,234,567.89]
        FormatNumber(-1234567.891) => [-1,234,567.89]
        FormatPercent(-0.256, 1) => [-25.6%]
        Format$(-1254.25, "Standard") => [-1,254.25]
        de-DE: € | , | . | 3;0 | 2 | 3 | 8 | , | . | 3;0 | 2 | 1 | 1
        FormatCurrency(1254.25) => [1.254,25 €]
        FormatCurrency(-1254.25) => [-1.254,25 €]
        FormatCurrency(-0.001) => [0,00 €]
        FormatCurrency(1234567.891) => [1.234.567,89 €]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [-,50 €]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(,50 €)]
        Format$(1254.25, "Currency") => [1.254,25 €]
        Format$(-1234567.891, "Currency") => [-1.234.567,89 €]
        FormatNumber(-1234567.891) => [-1.234.567,89]
        FormatPercent(-0.256, 1) => [-25,6%]
        Format$(-1254.25, "Standard") => [-1.254,25]
        de-AT: € | , | . | 3;0 | 2 | 2 | 9 | , | · | 3;0 | 2 | 1 | 1
        FormatCurrency(1254.25) => [€ 1.254,25]
        FormatCurrency(-1254.25) => [-€ 1.254,25]
        FormatCurrency(-0.001) => [€ 0,00]
        FormatCurrency(1234567.891) => [€ 1.234.567,89]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [-€ ,50]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(€ ,50)]
        Format$(1254.25, "Currency") => [€ 1·254,25]
        Format$(-1234567.891, "Currency") => [-€ 1·234·567,89]
        FormatNumber(-1234567.891) => [-1·234·567,89]
        FormatPercent(-0.256, 1) => [-25,6%]
        Format$(-1254.25, "Standard") => [-1·254,25]
        de-CH: CHF | . | ’ | 3;0 | 2 | 2 | 2 | . | ’ | 3;0 | 2 | 1 | 1
        FormatCurrency(1254.25) => [CHF 1’254.25]
        FormatCurrency(-1254.25) => [CHF-1’254.25]
        FormatCurrency(-0.001) => [CHF 0.00]
        FormatCurrency(1234567.891) => [CHF 1’234’567.89]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [CHF-.50]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(CHF.50)]
        Format$(1254.25, "Currency") => [CHF 1’254.25]
        Format$(-1234567.891, "Currency") => [CHF-1’234’567.89]
        FormatNumber(-1234567.891) => [-1’234’567.89]
        FormatPercent(-0.256, 1) => [-25.6%]
        Format$(-1254.25, "Standard") => [-1’254.25]
        fr-FR: € | , | ‧ | 3;0 | 2 | 3 | 8 | , | ‧ | 3;0 | 2 | 1 | 1
        FormatCurrency(1254.25) => [1‧254,25 €]
        FormatCurrency(-1254.25) => [-1‧254,25 €]
        FormatCurrency(-0.001) => [0,00 €]
        FormatCurrency(1234567.891) => [1‧234‧567,89 €]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [-,50 €]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(,50 €)]
        Format$(1254.25, "Currency") => [1‧254,25 €]
        Format$(-1234567.891, "Currency") => [-1‧234‧567,89 €]
        FormatNumber(-1234567.891) => [-1‧234‧567,89]
        FormatPercent(-0.256, 1) => [-25,6%]
        Format$(-1254.25, "Standard") => [-1‧254,25]
        fr-CA: $ | , | · | 3;0 | 2 | 3 | 15 | , | · | 3;0 | 2 | 1 | 1
        FormatCurrency(1254.25) => [1·254,25 $]
        FormatCurrency(-1254.25) => [(1·254,25 $)]
        FormatCurrency(-0.001) => [0,00 $]
        FormatCurrency(1234567.891) => [1·234·567,89 $]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [-,50 $]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(,50 $)]
        Format$(1254.25, "Currency") => [1·254,25 $]
        Format$(-1234567.891, "Currency") => [(1·234·567,89 $)]
        FormatNumber(-1234567.891) => [-1·234·567,89]
        FormatPercent(-0.256, 1) => [-25,6%]
        Format$(-1254.25, "Standard") => [-1·254,25]
        fr-CH: CHF | . | ‧ | 3;0 | 2 | 3 | 8 | , | ‧ | 3;0 | 2 | 1 | 1
        FormatCurrency(1254.25) => [1‧254.25 CHF]
        FormatCurrency(-1254.25) => [-1‧254.25 CHF]
        FormatCurrency(-0.001) => [0.00 CHF]
        FormatCurrency(1234567.891) => [1‧234‧567.89 CHF]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [-.50 CHF]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(.50 CHF)]
        Format$(1254.25, "Currency") => [1‧254,25 CHF]
        Format$(-1234567.891, "Currency") => [-1‧234‧567,89 CHF]
        FormatNumber(-1234567.891) => [-1‧234‧567,89]
        FormatPercent(-0.256, 1) => [-25,6%]
        Format$(-1254.25, "Standard") => [-1‧254,25]
        es-ES: € | , | . | 3;0 | 2 | 3 | 8 | , | . | 3;0 | 2 | 1 | 1
        FormatCurrency(1254.25) => [1.254,25 €]
        FormatCurrency(-1254.25) => [-1.254,25 €]
        FormatCurrency(-0.001) => [0,00 €]
        FormatCurrency(1234567.891) => [1.234.567,89 €]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [-,50 €]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(,50 €)]
        Format$(1254.25, "Currency") => [1.254,25 €]
        Format$(-1234567.891, "Currency") => [-1.234.567,89 €]
        FormatNumber(-1234567.891) => [-1.234.567,89]
        FormatPercent(-0.256, 1) => [-25,6%]
        Format$(-1254.25, "Standard") => [-1.254,25]
        it-IT: € | , | . | 3;0 | 2 | 3 | 8 | , | . | 3;0 | 2 | 1 | 1
        FormatCurrency(1254.25) => [1.254,25 €]
        FormatCurrency(-1254.25) => [-1.254,25 €]
        FormatCurrency(-0.001) => [0,00 €]
        FormatCurrency(1234567.891) => [1.234.567,89 €]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [-,50 €]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(,50 €)]
        Format$(1254.25, "Currency") => [1.254,25 €]
        Format$(-1234567.891, "Currency") => [-1.234.567,89 €]
        FormatNumber(-1234567.891) => [-1.234.567,89]
        FormatPercent(-0.256, 1) => [-25,6%]
        Format$(-1254.25, "Standard") => [-1.254,25]
        pt-BR: R$ | , | . | 3;0 | 2 | 2 | 9 | , | . | 3;0 | 2 | 1 | 1
        FormatCurrency(1254.25) => [R$ 1.254,25]
        FormatCurrency(-1254.25) => [-R$ 1.254,25]
        FormatCurrency(-0.001) => [R$ 0,00]
        FormatCurrency(1234567.891) => [R$ 1.234.567,89]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [-R$ ,50]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(R$ ,50)]
        Format$(1254.25, "Currency") => [R$ 1.254,25]
        Format$(-1234567.891, "Currency") => [-R$ 1.234.567,89]
        FormatNumber(-1234567.891) => [-1.234.567,89]
        FormatPercent(-0.256, 1) => [-25,6%]
        Format$(-1254.25, "Standard") => [-1.254,25]
        nl-NL: € | , | . | 3;0 | 2 | 2 | 12 | , | . | 3;0 | 2 | 1 | 1
        FormatCurrency(1254.25) => [€ 1.254,25]
        FormatCurrency(-1254.25) => [€ -1.254,25]
        FormatCurrency(-0.001) => [€ 0,00]
        FormatCurrency(1234567.891) => [€ 1.234.567,89]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [€ -,50]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(€ ,50)]
        Format$(1254.25, "Currency") => [€ 1.254,25]
        Format$(-1234567.891, "Currency") => [€ -1.234.567,89]
        FormatNumber(-1234567.891) => [-1.234.567,89]
        FormatPercent(-0.256, 1) => [-25,6%]
        Format$(-1254.25, "Standard") => [-1.254,25]
        da-DK: kr. | , | . | 3;0 | 2 | 3 | 8 | , | . | 3;0 | 2 | 1 | 1
        FormatCurrency(1254.25) => [1.254,25 kr.]
        FormatCurrency(-1254.25) => [-1.254,25 kr.]
        FormatCurrency(-0.001) => [0,00 kr.]
        FormatCurrency(1234567.891) => [1.234.567,89 kr.]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [-,50 kr.]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(,50 kr.)]
        Format$(1254.25, "Currency") => [1.254,25 kr.]
        Format$(-1234567.891, "Currency") => [-1.234.567,89 kr.]
        FormatNumber(-1234567.891) => [-1.234.567,89]
        FormatPercent(-0.256, 1) => [-25,6%]
        Format$(-1254.25, "Standard") => [-1.254,25]
        sv-SE: kr | , | · | 3;0 | 2 | 3 | 8 | , | · | 3;0 | 2 | 1 | 1
        FormatCurrency(1254.25) => [1·254,25 kr]
        FormatCurrency(-1254.25) => [-1·254,25 kr]
        FormatCurrency(-0.001) => [0,00 kr]
        FormatCurrency(1234567.891) => [1·234·567,89 kr]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [-,50 kr]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(,50 kr)]
        Format$(1254.25, "Currency") => [1·254,25 kr]
        Format$(-1234567.891, "Currency") => [-1·234·567,89 kr]
        FormatNumber(-1234567.891) => [-1·234·567,89]
        FormatPercent(-0.256, 1) => [-25,6%]
        Format$(-1254.25, "Standard") => [-1·254,25]
        nb-NO: kr | , | · | 3;0 | 2 | 2 | 12 | , | · | 3;0 | 2 | 1 | 1
        FormatCurrency(1254.25) => [kr 1·254,25]
        FormatCurrency(-1254.25) => [kr -1·254,25]
        FormatCurrency(-0.001) => [kr 0,00]
        FormatCurrency(1234567.891) => [kr 1·234·567,89]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [kr -,50]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(kr ,50)]
        Format$(1254.25, "Currency") => [kr 1·254,25]
        Format$(-1234567.891, "Currency") => [kr -1·234·567,89]
        FormatNumber(-1234567.891) => [-1·234·567,89]
        FormatPercent(-0.256, 1) => [-25,6%]
        Format$(-1254.25, "Standard") => [-1·254,25]
        fi-FI: € | , | · | 3;0 | 2 | 3 | 8 | , | · | 3;0 | 2 | 1 | 1
        FormatCurrency(1254.25) => [1·254,25 €]
        FormatCurrency(-1254.25) => [-1·254,25 €]
        FormatCurrency(-0.001) => [0,00 €]
        FormatCurrency(1234567.891) => [1·234·567,89 €]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [-,50 €]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(,50 €)]
        Format$(1254.25, "Currency") => [1·254,25 €]
        Format$(-1234567.891, "Currency") => [-1·234·567,89 €]
        FormatNumber(-1234567.891) => [-1·234·567,89]
        FormatPercent(-0.256, 1) => [-25,6%]
        Format$(-1254.25, "Standard") => [-1·254,25]
        cs-CZ: Kč | , | · | 3;0 | 2 | 3 | 8 | , | · | 3;0 | 2 | 1 | 1
        FormatCurrency(1254.25) => [1·254,25 Kč]
        FormatCurrency(-1254.25) => [-1·254,25 Kč]
        FormatCurrency(-0.001) => [0,00 Kč]
        FormatCurrency(1234567.891) => [1·234·567,89 Kč]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [-,50 Kč]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(,50 Kč)]
        Format$(1254.25, "Currency") => [1·254,25 Kč]
        Format$(-1234567.891, "Currency") => [-1·234·567,89 Kč]
        FormatNumber(-1234567.891) => [-1·234·567,89]
        FormatPercent(-0.256, 1) => [-25,6%]
        Format$(-1254.25, "Standard") => [-1·254,25]
        hu-HU: Ft | , | · | 3;0 | 2 | 3 | 8 | , | · | 3;0 | 2 | 1 | 1
        FormatCurrency(1254.25) => [1·254,25 Ft]
        FormatCurrency(-1254.25) => [-1·254,25 Ft]
        FormatCurrency(-0.001) => [0,00 Ft]
        FormatCurrency(1234567.891) => [1·234·567,89 Ft]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [-,50 Ft]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(,50 Ft)]
        Format$(1254.25, "Currency") => [1·254,25 Ft]
        Format$(-1234567.891, "Currency") => [-1·234·567,89 Ft]
        FormatNumber(-1234567.891) => [-1·234·567,89]
        FormatPercent(-0.256, 1) => [-25,6%]
        Format$(-1254.25, "Standard") => [-1·254,25]
        pl-PL: zł | , | · | 3;0 | 2 | 3 | 8 | , | · | 3;0 | 2 | 1 | 1
        FormatCurrency(1254.25) => [1·254,25 zł]
        FormatCurrency(-1254.25) => [-1·254,25 zł]
        FormatCurrency(-0.001) => [0,00 zł]
        FormatCurrency(1234567.891) => [1·234·567,89 zł]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [-,50 zł]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(,50 zł)]
        Format$(1254.25, "Currency") => [1·254,25 zł]
        Format$(-1234567.891, "Currency") => [-1·234·567,89 zł]
        FormatNumber(-1234567.891) => [-1·234·567,89]
        FormatPercent(-0.256, 1) => [-25,6%]
        Format$(-1254.25, "Standard") => [-1·254,25]
        ru-RU: ₽ | , | · | 3;0 | 2 | 3 | 8 | , | · | 3;0 | 2 | 1 | 1
        FormatCurrency(1254.25) => [1·254,25 ₽]
        FormatCurrency(-1254.25) => [-1·254,25 ₽]
        FormatCurrency(-0.001) => [0,00 ₽]
        FormatCurrency(1234567.891) => [1·234·567,89 ₽]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [-,50 ₽]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(,50 ₽)]
        Format$(1254.25, "Currency") => [1·254,25 ₽]
        Format$(-1234567.891, "Currency") => [-1·234·567,89 ₽]
        FormatNumber(-1234567.891) => [-1·234·567,89]
        FormatPercent(-0.256, 1) => [-25,6%]
        Format$(-1254.25, "Standard") => [-1·254,25]
        tr-TR: ₺ | , | . | 3;0 | 2 | 0 | 1 | , | . | 3;0 | 2 | 1 | 1
        FormatCurrency(1254.25) => [₺1.254,25]
        FormatCurrency(-1254.25) => [-₺1.254,25]
        FormatCurrency(-0.001) => [₺0,00]
        FormatCurrency(1234567.891) => [₺1.234.567,89]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [-₺,50]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(₺,50)]
        Format$(1254.25, "Currency") => [₺1.254,25]
        Format$(-1234567.891, "Currency") => [-₺1.234.567,89]
        FormatNumber(-1234567.891) => [-1.234.567,89]
        FormatPercent(-0.256, 1) => [-25,6%]
        Format$(-1254.25, "Standard") => [-1.254,25]
        he-IL: ₪ | . | , | 3;0 | 2 | 2 | 2 | . | , | 3;0 | 2 | 1 | 1
        FormatCurrency(1254.25) => [₪ 1,254.25]
        FormatCurrency(-1254.25) => [₪-1,254.25]
        FormatCurrency(-0.001) => [₪ 0.00]
        FormatCurrency(1234567.891) => [₪ 1,234,567.89]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [₪-.50]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(₪.50)]
        Format$(1254.25, "Currency") => [₪ 1,254.25]
        Format$(-1234567.891, "Currency") => [₪-1,234,567.89]
        FormatNumber(-1234567.891) => [-1,234,567.89]
        FormatPercent(-0.256, 1) => [-25.6%]
        Format$(-1254.25, "Standard") => [-1,254.25]
        ja-JP: ¥ | . | , | 3;0 | 0 | 0 | 1 | . | , | 3;0 | 2 | 1 | 1
        FormatCurrency(1254.25) => [¥1,254]
        FormatCurrency(-1254.25) => [-¥1,254]
        FormatCurrency(-0.001) => [¥0]
        FormatCurrency(1234567.891) => [¥1,234,568]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [-¥.50]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(¥.50)]
        Format$(1254.25, "Currency") => [¥1,254]
        Format$(-1234567.891, "Currency") => [-¥1,234,568]
        FormatNumber(-1234567.891) => [-1,234,567.89]
        FormatPercent(-0.256, 1) => [-25.6%]
        Format$(-1254.25, "Standard") => [-1,254.25]
        zh-CN: ¥ | . | , | 3;0 | 2 | 0 | 2 | . | , | 3;0 | 2 | 1 | 1
        FormatCurrency(1254.25) => [¥1,254.25]
        FormatCurrency(-1254.25) => [¥-1,254.25]
        FormatCurrency(-0.001) => [¥0.00]
        FormatCurrency(1234567.891) => [¥1,234,567.89]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [¥-.50]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(¥.50)]
        Format$(1254.25, "Currency") => [¥1,254.25]
        Format$(-1234567.891, "Currency") => [¥-1,234,567.89]
        FormatNumber(-1234567.891) => [-1,234,567.89]
        FormatPercent(-0.256, 1) => [-25.6%]
        Format$(-1254.25, "Standard") => [-1,254.25]
        en-IN: ₹ | . | , | 3;2;0 | 2 | 2 | 12 | . | , | 3;2;0 | 2 | 1 | 1
        FormatCurrency(1254.25) => [₹ 1254.25]
        FormatCurrency(-1254.25) => [₹ -1254.25]
        FormatCurrency(-0.001) => [₹ 0.00]
        FormatCurrency(1234567.891) => [₹ 1234567.89]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [₹ -.50]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(₹ .50)]
        Format$(1254.25, "Currency") => [₹ 1,254.25]
        Format$(-1234567.891, "Currency") => [₹ -1,234,567.89]
        FormatNumber(-1234567.891) => [-1234567.89]
        FormatPercent(-0.256, 1) => [-25.6%]
        Format$(-1254.25, "Standard") => [-1,254.25]
        fa-IR: ريال | / | , | 3;0 | 2 | 1 | 6 | / | , | 3;0 | 2 | 3 | 1
        FormatCurrency(1254.25) => [1,254/25ريال]
        FormatCurrency(-1254.25) => [1,254/25-ريال]
        FormatCurrency(-0.001) => [0/00ريال]
        FormatCurrency(1234567.891) => [1,234,567/89ريال]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [/50-ريال]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(/50ريال)]
        Format$(1254.25, "Currency") => [1,254/25ريال]
        Format$(-1234567.891, "Currency") => [1,234,567/89-ريال]
        FormatNumber(-1234567.891) => [1,234,567/89-]
        FormatPercent(-0.256, 1) => [25/6-%]
        Format$(-1254.25, "Standard") => [-1,254/25]
        lt-LT: € | , | · | 3;0 | 2 | 3 | 8 | , | · | 3;0 | 2 | 1 | 1
        FormatCurrency(1254.25) => [1·254,25 €]
        FormatCurrency(-1254.25) => [-1·254,25 €]
        FormatCurrency(-0.001) => [0,00 €]
        FormatCurrency(1234567.891) => [1·234·567,89 €]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [-,50 €]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(,50 €)]
        Format$(1254.25, "Currency") => [1·254,25 €]
        Format$(-1234567.891, "Currency") => [-1·234·567,89 €]
        FormatNumber(-1234567.891) => [-1·234·567,89]
        FormatPercent(-0.256, 1) => [-25,6%]
        Format$(-1254.25, "Standard") => [-1·254,25]
        ar-AE: د.إ.¶ | . | , | 3;0 | 2 | 3 | 8 | . | , | 3;0 | 2 | 1 | 1
        FormatCurrency(1254.25) => [1,254.25 د.إ.¶]
        FormatCurrency(-1254.25) => [-1,254.25 د.إ.¶]
        FormatCurrency(-0.001) => [0.00 د.إ.¶]
        FormatCurrency(1234567.891) => [1,234,567.89 د.إ.¶]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [-.50 د.إ.¶]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(.50 د.إ.¶)]
        Format$(1254.25, "Currency") => [1,254.25 د.إ.¶]
        Format$(-1234567.891, "Currency") => [-1,234,567.89 د.إ.¶]
        FormatNumber(-1234567.891) => [-1,234,567.89]
        FormatPercent(-0.256, 1) => [-25.6%]
        Format$(-1254.25, "Standard") => [-1,254.25]
        """;

    // One setting changed at a time, over en-US: its name, its number and its value.
    private const string BySetting = """
        iCurrDigits 19 0:
        FormatCurrency(1254.25) => [$1,254]
        Format$(1254.25, "Currency") => [$1,254]
        FormatCurrency(-1254.25) => [($1,254)]
        Format$(-1254.25, "Currency") => [($1,254)]
        FormatCurrency(0.5) => [$1]
        Format$(0.5, "Currency") => [$1]
        FormatCurrency(-0.5) => [($1)]
        Format$(-0.5, "Currency") => [($1)]
        FormatCurrency(-0.001) => [$0]
        iCurrDigits 19 1:
        FormatCurrency(1254.25) => [$1,254.3]
        Format$(1254.25, "Currency") => [$1,254.3]
        FormatCurrency(-1254.25) => [($1,254.3)]
        Format$(-1254.25, "Currency") => [($1,254.3)]
        FormatCurrency(0.5) => [$0.5]
        Format$(0.5, "Currency") => [$0.5]
        FormatCurrency(-0.5) => [($0.5)]
        Format$(-0.5, "Currency") => [($0.5)]
        FormatCurrency(-0.001) => [$0.0]
        iCurrDigits 19 3:
        FormatCurrency(1254.25) => [$1,254.250]
        Format$(1254.25, "Currency") => [$1,254.250]
        FormatCurrency(-1254.25) => [($1,254.250)]
        Format$(-1254.25, "Currency") => [($1,254.250)]
        FormatCurrency(0.5) => [$0.500]
        Format$(0.5, "Currency") => [$0.500]
        FormatCurrency(-0.5) => [($0.500)]
        Format$(-0.5, "Currency") => [($0.500)]
        FormatCurrency(-0.001) => [($0.001)]
        iCurrency 1B 0:
        FormatCurrency(1254.25) => [$1,254.25]
        iCurrency 1B 1:
        FormatCurrency(1254.25) => [1,254.25$]
        Format$(1254.25, "Currency") => [1,254.25$]
        FormatCurrency(0.5) => [0.50$]
        Format$(0.5, "Currency") => [0.50$]
        FormatCurrency(-0.001) => [0.00$]
        Format$(-0.001, "Currency") => [0.00$]
        FormatCurrency(0) => [0.00$]
        Format$(0, "Currency") => [0.00$]
        FormatCurrency(1234567.891) => [1,234,567.89$]
        iCurrency 1B 2:
        FormatCurrency(1254.25) => [$ 1,254.25]
        Format$(1254.25, "Currency") => [$ 1,254.25]
        FormatCurrency(0.5) => [$ 0.50]
        Format$(0.5, "Currency") => [$ 0.50]
        FormatCurrency(-0.001) => [$ 0.00]
        Format$(-0.001, "Currency") => [$ 0.00]
        FormatCurrency(0) => [$ 0.00]
        Format$(0, "Currency") => [$ 0.00]
        FormatCurrency(1234567.891) => [$ 1,234,567.89]
        iCurrency 1B 3:
        FormatCurrency(1254.25) => [1,254.25 $]
        Format$(1254.25, "Currency") => [1,254.25 $]
        FormatCurrency(0.5) => [0.50 $]
        Format$(0.5, "Currency") => [0.50 $]
        FormatCurrency(-0.001) => [0.00 $]
        Format$(-0.001, "Currency") => [0.00 $]
        FormatCurrency(0) => [0.00 $]
        Format$(0, "Currency") => [0.00 $]
        FormatCurrency(1234567.891) => [1,234,567.89 $]
        iDigits 11 0:
        FormatNumber(1254.25) => [1,254]
        FormatPercent(1254.25) => [125,425%]
        FormatNumber(-1254.25) => [-1,254]
        FormatPercent(-1254.25) => [-125,425%]
        FormatNumber(0.5) => [1]
        FormatPercent(0.5) => [50%]
        FormatNumber(-0.5) => [-1]
        FormatPercent(-0.5) => [-50%]
        FormatNumber(-0.001) => [0]
        iDigits 11 1:
        FormatNumber(1254.25) => [1,254.3]
        FormatPercent(1254.25) => [125,425.0%]
        FormatNumber(-1254.25) => [-1,254.3]
        FormatPercent(-1254.25) => [-125,425.0%]
        FormatNumber(0.5) => [0.5]
        FormatPercent(0.5) => [50.0%]
        FormatNumber(-0.5) => [-0.5]
        FormatPercent(-0.5) => [-50.0%]
        FormatNumber(-0.001) => [0.0]
        iDigits 11 3:
        FormatNumber(1254.25) => [1,254.250]
        FormatPercent(1254.25) => [125,425.000%]
        FormatNumber(-1254.25) => [-1,254.250]
        FormatPercent(-1254.25) => [-125,425.000%]
        FormatNumber(0.5) => [0.500]
        FormatPercent(0.5) => [50.000%]
        FormatNumber(-0.5) => [-0.500]
        FormatPercent(-0.5) => [-50.000%]
        FormatNumber(-0.001) => [-0.001]
        iLZero 12 0:
        FormatCurrency(0.5) => [$.50]
        FormatNumber(0.5) => [.50]
        FormatCurrency(-0.5) => [($.50)]
        FormatNumber(-0.5) => [-.50]
        FormatCurrency(-0.001) => [$.00]
        FormatNumber(-0.001) => [.00]
        FormatPercent(-0.001) => [-.10%]
        FormatCurrency(0) => [$.00]
        FormatNumber(0) => [.00]
        iNegCurr 1C 0:
        FormatCurrency(-1254.25) => [($1,254.25)]
        iNegCurr 1C 1:
        FormatCurrency(-1254.25) => [-$1,254.25]
        Format$(-1254.25, "Currency") => [-$1,254.25]
        iNegCurr 1C 2:
        FormatCurrency(-1254.25) => [$-1,254.25]
        Format$(-1254.25, "Currency") => [$-1,254.25]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [$-.50]
        iNegCurr 1C 3:
        FormatCurrency(-1254.25) => [$1,254.25-]
        Format$(-1254.25, "Currency") => [$1,254.25-]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [$.50-]
        iNegCurr 1C 4:
        FormatCurrency(-1254.25) => [(1,254.25$)]
        Format$(-1254.25, "Currency") => [(1,254.25$)]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [-.50$]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(.50$)]
        iNegCurr 1C 5:
        FormatCurrency(-1254.25) => [-1,254.25$]
        Format$(-1254.25, "Currency") => [-1,254.25$]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [-.50$]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(.50$)]
        iNegCurr 1C 6:
        FormatCurrency(-1254.25) => [1,254.25-$]
        Format$(-1254.25, "Currency") => [1,254.25-$]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [.50-$]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(.50$)]
        iNegCurr 1C 7:
        FormatCurrency(-1254.25) => [1,254.25$-]
        Format$(-1254.25, "Currency") => [1,254.25$-]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [.50$-]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(.50$)]
        iNegCurr 1C 8:
        FormatCurrency(-1254.25) => [-1,254.25 $]
        Format$(-1254.25, "Currency") => [-1,254.25 $]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [-.50 $]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(.50 $)]
        iNegCurr 1C 9:
        FormatCurrency(-1254.25) => [-$ 1,254.25]
        Format$(-1254.25, "Currency") => [-$ 1,254.25]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [-$ .50]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [($ .50)]
        iNegCurr 1C 10:
        FormatCurrency(-1254.25) => [1,254.25 $-]
        Format$(-1254.25, "Currency") => [1,254.25 $-]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [.50 $-]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(.50 $)]
        iNegCurr 1C 11:
        FormatCurrency(-1254.25) => [$ 1,254.25-]
        Format$(-1254.25, "Currency") => [$ 1,254.25-]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [$ .50-]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [($ .50)]
        iNegCurr 1C 12:
        FormatCurrency(-1254.25) => [$ -1,254.25]
        Format$(-1254.25, "Currency") => [$ -1,254.25]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [$ -.50]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [($ .50)]
        iNegCurr 1C 13:
        FormatCurrency(-1254.25) => [1,254.25- $]
        Format$(-1254.25, "Currency") => [1,254.25- $]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [.50- $]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(.50 $)]
        iNegCurr 1C 14:
        FormatCurrency(-1254.25) => [($ 1,254.25)]
        Format$(-1254.25, "Currency") => [($ 1,254.25)]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [-$ .50]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [($ .50)]
        iNegCurr 1C 15:
        FormatCurrency(-1254.25) => [(1,254.25 $)]
        Format$(-1254.25, "Currency") => [(1,254.25 $)]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [-.50 $]
        FormatCurrency(-0.5, 2, vbFalse, vbTrue) => [(.50 $)]
        iNegNumber 1010 0:
        FormatNumber(-1254.25) => [(1,254.25)]
        FormatPercent(-1254.25) => [(125,425.00%)]
        FormatNumber(-0.5) => [(0.50)]
        FormatPercent(-0.5) => [(50.00%)]
        FormatPercent(-0.001) => [(0.10%)]
        FormatNumber(-1234567.891) => [(1,234,567.89)]
        FormatPercent(-1234567.891) => [(123,456,789.10%)]
        FormatNumber(-1254.25, 1) => [(1,254.3)]
        FormatNumber(-0.5, 2, vbFalse) => [(.50)]
        iNegNumber 1010 1:
        FormatCurrency(1254.25) => [$1,254.25]
        iNegNumber 1010 2:
        FormatNumber(-1254.25) => [- 1,254.25]
        FormatPercent(-1254.25) => [- 125,425.00%]
        FormatNumber(-0.5) => [- 0.50]
        FormatPercent(-0.5) => [- 50.00%]
        FormatPercent(-0.001) => [- 0.10%]
        FormatNumber(-1234567.891) => [- 1,234,567.89]
        FormatPercent(-1234567.891) => [- 123,456,789.10%]
        FormatNumber(-1254.25, 1) => [- 1,254.3]
        FormatNumber(-1254.25, 2, vbTrue, vbFalse) => [- 1,254.25]
        iNegNumber 1010 3:
        FormatNumber(-1254.25) => [1,254.25-]
        FormatPercent(-1254.25) => [125,425.00-%]
        FormatNumber(-0.5) => [0.50-]
        FormatPercent(-0.5) => [50.00-%]
        FormatPercent(-0.001) => [0.10-%]
        FormatNumber(-1234567.891) => [1,234,567.89-]
        FormatPercent(-1234567.891) => [123,456,789.10-%]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [$.50-]
        FormatCurrency(-0.5, 2, vbTrue, vbFalse) => [$0.50-]
        iNegNumber 1010 4:
        FormatNumber(-1254.25) => [1,254.25 -]
        FormatPercent(-1254.25) => [125,425.00 -%]
        FormatNumber(-0.5) => [0.50 -]
        FormatPercent(-0.5) => [50.00 -%]
        FormatPercent(-0.001) => [0.10 -%]
        FormatNumber(-1234567.891) => [1,234,567.89 -]
        FormatPercent(-1234567.891) => [123,456,789.10 -%]
        FormatCurrency(-0.5, 2, vbFalse, vbFalse) => [$.50-]
        FormatCurrency(-0.5, 2, vbTrue, vbFalse) => [$0.50-]
        sGrouping 10 3:
        FormatCurrency(1254.25) => [$1,254.25]
        sGrouping 10 0;0:
        FormatNumber(1254.25) => [1254.25]
        FormatPercent(1254.25) => [125425.00%]
        FormatNumber(-1254.25) => [-1254.25]
        FormatPercent(-1254.25) => [-125425.00%]
        FormatNumber(1234567.891) => [1234567.89]
        FormatPercent(1234567.891) => [123456789.10%]
        FormatNumber(-1234567.891) => [-1234567.89]
        FormatPercent(-1234567.891) => [-123456789.10%]
        FormatNumber(-1254.25, 1) => [-1254.3]
        sGrouping 10 2;0:
        FormatNumber(1254.25) => [12,54.25]
        FormatPercent(1254.25) => [12,54,25.00%]
        FormatNumber(-1254.25) => [-12,54.25]
        FormatPercent(-1254.25) => [-12,54,25.00%]
        FormatNumber(1234567.891) => [1,23,45,67.89]
        FormatPercent(1234567.891) => [1,23,45,67,89.10%]
        FormatNumber(-1234567.891) => [-1,23,45,67.89]
        FormatPercent(-1234567.891) => [-1,23,45,67,89.10%]
        FormatNumber(-1254.25, 1) => [-12,54.3]
        sGrouping 10 4;0:
        FormatNumber(1254.25) => [1254.25]
        FormatPercent(1254.25) => [12,5425.00%]
        FormatNumber(-1254.25) => [-1254.25]
        FormatPercent(-1254.25) => [-12,5425.00%]
        FormatNumber(1234567.891) => [123,4567.89]
        FormatPercent(1234567.891) => [1,2345,6789.10%]
        FormatNumber(-1234567.891) => [-123,4567.89]
        FormatPercent(-1234567.891) => [-1,2345,6789.10%]
        FormatNumber(-1254.25, 1) => [-1254.3]
        sGrouping 10 3;2;0:
        FormatNumber(1254.25) => [1254.25]
        FormatPercent(1254.25) => [125425.00%]
        FormatNumber(-1254.25) => [-1254.25]
        FormatPercent(-1254.25) => [-125425.00%]
        FormatNumber(1234567.891) => [1234567.89]
        FormatPercent(1234567.891) => [123456789.10%]
        FormatNumber(-1234567.891) => [-1234567.89]
        FormatPercent(-1234567.891) => [-123456789.10%]
        FormatNumber(-1254.25, 1) => [-1254.3]
        FormatNumber(1254.25, 2, vbTrue, vbFalse, vbTrue) => [1,254.25]
        sMonGrouping 18 3:
        FormatCurrency(1254.25) => [$1,254.25]
        sMonGrouping 18 0;0:
        FormatCurrency(1254.25) => [$1254.25]
        FormatCurrency(-1254.25) => [($1254.25)]
        FormatCurrency(1234567.891) => [$1234567.89]
        FormatCurrency(-1234567.891) => [($1234567.89)]
        FormatCurrency(1254.25, 1) => [$1254.3]
        FormatCurrency(-1254.25, 2, vbTrue, vbFalse, vbTrue) => [-$1254.25]
        sMonGrouping 18 2;0:
        FormatCurrency(1254.25) => [$12,54.25]
        FormatCurrency(-1254.25) => [($12,54.25)]
        FormatCurrency(1234567.891) => [$1,23,45,67.89]
        FormatCurrency(-1234567.891) => [($1,23,45,67.89)]
        FormatCurrency(1254.25, 1) => [$12,54.3]
        FormatCurrency(-1254.25, 2, vbTrue, vbFalse, vbTrue) => [-$12,54.25]
        sMonGrouping 18 4;0:
        FormatCurrency(1254.25) => [$1254.25]
        FormatCurrency(-1254.25) => [($1254.25)]
        FormatCurrency(1234567.891) => [$123,4567.89]
        FormatCurrency(-1234567.891) => [($123,4567.89)]
        FormatCurrency(1254.25, 1) => [$1254.3]
        FormatCurrency(-1254.25, 2, vbTrue, vbFalse, vbTrue) => [-$1254.25]
        sMonGrouping 18 3;2;0:
        FormatCurrency(1254.25) => [$1254.25]
        FormatCurrency(-1254.25) => [($1254.25)]
        FormatCurrency(1234567.891) => [$1234567.89]
        FormatCurrency(-1234567.891) => [($1234567.89)]
        FormatCurrency(1254.25, 1) => [$1254.3]
        """;

    public static TheoryData<string> Languages() => [.. Blocks(ByLanguage).Select(block => block.Head)];
    public static TheoryData<string> Changes() => [.. Blocks(BySetting).Select(block => block.Head)];

    [Theory]
    [MemberData(nameof(Languages))]
    public async Task Money_and_figures_follow_the_regional_settings(string head)
    {
        var values = head[(head.IndexOf(": ", StringComparison.Ordinal) + 2)..].Split(" | ").Select(Read).ToArray();
        await Check(head[..head.IndexOf(':')], values, Blocks(ByLanguage).Single(block => block.Head == head).Rows);
    }

    [Theory]
    [MemberData(nameof(Changes))]
    public async Task Each_setting_does_what_it_does_in_VB6(string head)
    {
        var parts = head.TrimEnd(':').Split(' ');
        var values = (string[])EnUs.Clone();
        values[Array.IndexOf(Settings, Convert.ToUInt32(parts[1], 16))] = parts[2];
        await Check("en-US", values, Blocks(BySetting).Single(block => block.Head == head).Rows);
    }

    private async Task Check(string language, string[] values, List<(string Call, string Answer)> rows)
    {
        using (VbLocale.Use(new CultureInfo(language, false), "", (_, type) =>
            Array.IndexOf(Settings, type & 0x7fffffff) is var at and >= 0 ? values[at] : null))
            await Run(string.Concat(rows.Select(row => $"Debug.Print {row.Call}\n")));

        debug.Select(value => value.Value).Zip(rows, (shown, row) => $"{row.Call}: {shown}")
            .Should().Equal(rows.Select(row => $"{row.Call}: {row.Answer}"));
    }

    // Windows' own settings where there are any, and ICU's elsewhere: both have the euro behind the amount.
    [Fact]
    public async Task The_euro_stands_behind_the_amount_in_Germany()
    {
        using (VbLocale.Use(CultureInfo.GetCultureInfo("de-DE")))
            await Run("Debug.Print FormatCurrency(1254.25)\nDebug.Print Format$(-1254.25, \"Currency\")\n");

        AssertDebugLog([new Vb6Value("1.254,25 €"), new Vb6Value("-1.254,25 €")]);
    }

    [WindowsOnlyFact]
    public async Task An_American_debt_is_in_parentheses_on_Windows()
    {
        using (VbLocale.Use(CultureInfo.GetCultureInfo("en-US")))
            await Run("Debug.Print FormatCurrency(-1254.25)\n");

        AssertDebugLog([new Vb6Value("($1,254.25)")]);
    }

    [Theory]
    [InlineData("3;0", new[] { 3 })]
    [InlineData("3", new[] { 3 })]
    [InlineData("3;2;0", new[] { 3, 2 })]
    [InlineData("0;0", new[] { 0 })]
    [InlineData("0", new[] { 0 })]
    [InlineData("", null)]
    [InlineData("x", null)]
    [InlineData("12;0", null)]
    [InlineData("0;3;0", null)]
    public void A_grouping_setting_is_read_as_sizes(string setting, int[]? sizes) =>
        WindowsNumberLocale.GroupSizes(setting).Should().Equal(sizes);

    private static string Read(string text) => text.Replace('·', '\u00a0').Replace('‧', '\u202f').Replace('¶', '\u200f');

    private static IEnumerable<(string Head, List<(string Call, string Answer)> Rows)> Blocks(string measured)
    {
        string? head = null;
        List<(string, string)> rows = [];
        foreach (var line in measured.Split('\n').Select(line => line.TrimEnd('\r')))
        {
            int at = line.IndexOf(" => [", StringComparison.Ordinal);
            if (at >= 0)
            {
                rows.Add((line[..at], Read(line[(at + 5)..^1])));
                continue;
            }
            if (head is not null)
                yield return (head, rows);
            (head, rows) = (line, []);
        }
        if (head is not null)
            yield return (head, rows);
    }
}
