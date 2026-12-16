using System.Globalization;
using HexIDE.Localization;
using PropertyChanged.SourceGenerator;

namespace HexIDE.Printing;

internal sealed partial class PrintSetupViewModel : IDialog
{
    private readonly ILocalizationService localization;
    private readonly CultureInfo culture;
    private readonly Func<PrintPageSetup, bool> fitsPage;
    public string Title { get; }
    public bool CanResize => false;
    public event Action<bool>? CloseRequested;
    public DelegateCommand AcceptCommand { get; }
    public DelegateCommand CancelCommand { get; }
    internal PrintPageSetup? Accepted { get; private set; }

    [Notify] private int paperIndex;
    [Notify] private int orientationIndex;
    [Notify] private string? leftMargin;
    [Notify] private string? topMargin;
    [Notify] private string? rightMargin;
    [Notify] private string? bottomMargin;
    [Notify] private string? fontFamily;
    [Notify] private string? fontSize;
    [Notify] private bool lineNumbers;
    [Notify, AlsoNotify(nameof(HasValidationMessage))] private string? validationMessage;
    public bool HasValidationMessage => ValidationMessage is not null;

    internal PrintSetupViewModel(PrintPageSetup initial, CultureInfo culture, ILocalizationService localization,
        Func<PrintPageSetup, bool> fitsPage)
    {
        this.localization = localization;
        this.culture = culture;
        this.fitsPage = fitsPage;
        Title = localization.GetString("Str.Print.SetupTitle");
        paperIndex = (int)initial.Paper;
        orientationIndex = initial.Landscape ? 1 : 0;
        leftMargin = InMillimeters(initial.Margins.Left);
        topMargin = InMillimeters(initial.Margins.Top);
        rightMargin = InMillimeters(initial.Margins.Right);
        bottomMargin = InMillimeters(initial.Margins.Bottom);
        fontFamily = initial.FontFamily;
        fontSize = initial.FontSize.ToString(culture);
        lineNumbers = initial.LineNumbers;
        AcceptCommand = new DelegateCommand(Accept);
        CancelCommand = new DelegateCommand(() => CloseRequested?.Invoke(false));
    }

    private string InMillimeters(double points) => (points / PrintPageSetup.PointsPerMillimeter).ToString("0.########", culture);

    private bool TryNumber(string? value, out double result) =>
        double.TryParse(value, NumberStyles.Float, culture, out result) && double.IsFinite(result);

    private void Accept()
    {
        if (PaperIndex is < 0 or > 1 || OrientationIndex is < 0 or > 1
            || string.IsNullOrWhiteSpace(FontFamily) || !TryNumber(FontSize, out var size) || size <= 0
            || !TryNumber(LeftMargin, out var left) || !TryNumber(TopMargin, out var top)
            || !TryNumber(RightMargin, out var right) || !TryNumber(BottomMargin, out var bottom))
        {
            ValidationMessage = localization.GetString("Str.Print.InvalidSetup");
            return;
        }

        const double scale = PrintPageSetup.PointsPerMillimeter;
        var candidate = new PrintPageSetup((PrintPaper)PaperIndex, OrientationIndex == 1,
            new PrintMargins(left * scale, top * scale, right * scale, bottom * scale), FontFamily.Trim(), size, LineNumbers);
        if (!fitsPage(candidate))
        {
            ValidationMessage = localization.GetString("Str.Print.InvalidSetup");
            return;
        }
        Accepted = candidate;
        CloseRequested?.Invoke(true);
    }
}
