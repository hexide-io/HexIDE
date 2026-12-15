using System.Globalization;

namespace HexIDE.Printing;

internal enum PrintPaper { A4, Letter }

internal sealed record PrintPageSetup(PrintPaper Paper, bool Landscape, PrintMargins Margins,
    string FontFamily, double FontSize, bool LineNumbers)
{
    internal const double PointsPerMillimeter = 72 / 25.4;

    // CLDR supplemental paper-size data. A4 is the world default, including when the host has no region.
    // https://unicode.org/reports/tr35/tr35-general.html#Measurement_System_Data
    internal static PrintPaper PaperForRegion(string region) =>
        region is "BZ" or "CA" or "CL" or "CO" or "CR" or "GT" or "MX" or "NI" or "PA" or "PH" or "PR" or "SV" or "US" or "VE"
            ? PrintPaper.Letter : PrintPaper.A4;

    internal static PrintPageSetup Defaults(CultureInfo? culture, string editorFamily, double editorSize)
    {
        var region = culture is { IsNeutralCulture: false } && culture.Name.Length > 0
            ? new RegionInfo(culture.Name).TwoLetterISORegionName : "";
        // The editor size is in DIPs (96 per inch). The PDF and its Setup size are in points (72 per inch).
        return new(PaperForRegion(region), false, PrintMargins.Default, editorFamily, editorSize * 72 / 96, false);
    }

    internal PrintLayoutSettings Layout(int tabWidth)
    {
        var (width, height) = Paper == PrintPaper.Letter
            ? (612d, 792d) : (210 * PointsPerMillimeter, 297 * PointsPerMillimeter);
        if (Landscape)
            (width, height) = (height, width);
        // A PDF has the whole sheet available. There are no device margins to clamp to.
        return new(width, height, new PrintBounds(0, 0, width, height), Margins, FontSize, tabWidth, LineNumbers);
    }
}
