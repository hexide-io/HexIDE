using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.Localization;

namespace HexIDE.Integration.Tests.Addins;

/// <summary>
/// The consent dialog's verdict line and title line wrap, rather than run off the dialog's right edge (#7022). Before,
/// neither wrapped. The unrecognised-root verdict ends with the root's fingerprint, which a person is told to compare, and
/// in English the fingerprint was cut off. In Greek, the unsigned verdict lost the word for "valid". An add-in's own title
/// is the publisher's to choose, and a long one hid the version beside it.
/// </summary>
public class AddinConsentDialogWrapTests
{
    private const string Fingerprint = "0f3c9a51d27e84b6c1a09e5f7d3b2846a1c0e9f87d6b5a4c3e2f1d0c9b8a7e6f";

    [AvaloniaFact]
    public void The_unrecognised_root_verdict_wraps_and_shows_the_whole_fingerprint()
    {
        var vm = new AddinConsentDialogViewModel("Probe", "1.0", "Someone", verifiedPublisher: null,
            new LocalizationService(), unrecognisedRootFingerprint: Fingerprint);
        vm.PublisherLine.Should().EndWith(Fingerprint + ")");

        Arranged(vm, view => FitsItsWidth(TextBlockShowing(view, vm.PublisherLine)));
    }

    // #7787: one warning for every add-in without a verified publisher, true whether it has no signature or an untrusted one.
    [AvaloniaTheory]
    [InlineData(null, null, true)]
    [InlineData(null, Fingerprint, true)]
    [InlineData("Example Ltd", null, false)]
    public void The_warning_shows_for_every_unverified_add_in(string? publisher, string? root, bool shown)
    {
        var localization = new LocalizationService();
        localization.Apply("en");
        var warning = localization.GetString("Str.Dialog.AddinConsent.UnsignedWarning");
        warning.Should().Contain("can't verify who made").And.Contain("Only allow it if you built it yourself").And.NotContain("NOT signed");
        var vm = new AddinConsentDialogViewModel("Probe", "1.0", "Someone", publisher, localization, unrecognisedRootFingerprint: root);

        Arranged(vm, view => view.GetVisualDescendants().OfType<TextBlock>()
            .Count(t => t.Text == warning && t.IsEffectivelyVisible).Should().Be(shown ? 1 : 0));
    }

    [AvaloniaFact]
    public void A_long_add_in_title_wraps_and_keeps_its_version_in_view()
    {
        var vm = new AddinConsentDialogViewModel(
            "A deliberately long add-in title that a publisher is free to choose for its package", "12.345.6789",
            "Someone", "Example Ltd", new LocalizationService());

        Arranged(vm, view => FitsItsWidth(view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Inlines is { Count: > 0 })));
    }

    // The window is closed whatever the assertions do: SuiteLeakChecks fails the suite on any window a test leaves open.
    private static void Arranged(AddinConsentDialogViewModel vm, Action<AddinConsentDialog> check)
    {
        var view = new AddinConsentDialog { DataContext = vm };
        var window = new Window { Content = view, SizeToContent = SizeToContent.WidthAndHeight };
        try
        {
            window.Show();
            window.UpdateLayout();
            check(view);
        }
        finally
        {
            window.Close();
        }
    }

    private static TextBlock TextBlockShowing(Visual view, string text) =>
        view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == text);

    private static void FitsItsWidth(TextBlock block)
    {
        block.TextLayout.WidthIncludingTrailingWhitespace.Should().BeLessThanOrEqualTo(block.Bounds.Width + 0.5,
            "no line may run past the right edge of the block it's drawn in");
        block.TextLayout.TextLines.Count.Should().BeGreaterThan(1, "the text is longer than one line of the dialog");
        block.TextWrapping.Should().Be(Avalonia.Media.TextWrapping.Wrap, "a line the dialog can't widen must wrap");
    }
}
