using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using HexIDE.Forms.ViewModels.Options;
using HexIDE.Forms.Views.Options;
using HexIDE.IDE;
using HexIDE.Localization;

namespace HexIDE.Integration.Tests.Views;

/// <summary>Letters in Options' Language list go to a row and pick nothing: a language is switched to as soon as it's picked (#8544).</summary>
public class LanguageListTypingTests
{
    [AvaloniaTheory]
    [InlineData("de", "de")]          // past Dansk, which "d" goes to
    [InlineData("D", "da")]
    [InlineData(" de", "de")]         // Space opened the list just before
    [InlineData("bahasa i", "id")]
    [InlineData("ce", "cs")]          // Čeština, without its accent
    [InlineData("SU", "fi")]          // Suomi
    [InlineData("german", "de")]      // no language's own name begins so
    [InlineData("р", "ru")]           // a Cyrillic letter
    public void Letters_go_to_a_language_and_Enter_picks_it(string letters, string expected)
    {
        using var page = new Page();
        page.Type(letters);

        page.Box.IsDropDownOpen.Should().BeTrue();
        page.FocusedRow.Should().Be(expected);
        page.Switched.Should().BeEmpty("only a pick switches the language");
        page.Box.SelectedItem.Should().BeOfType<LanguageInfo>().Which.Id.Should().Be("en");

        page.Window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        page.Switched.Should().Equal(expected);
        page.Box.IsDropDownOpen.Should().BeFalse();
    }

    [AvaloniaFact]
    public void Letters_that_no_name_begins_with_change_nothing()
    {
        using var page = new Page();
        page.Type("q");
        page.Box.IsDropDownOpen.Should().BeFalse();
        page.Switched.Should().BeEmpty();
    }

    private sealed class Page : IDisposable
    {
        internal readonly List<string> Switched = [];
        internal readonly Window Window;
        internal readonly ComboBox Box;

        internal Page()
        {
            var settings = Substitute.For<ISettingsService>();
            settings.ActiveLanguage.Returns("en");
            var all = new LocalizationService();
            var languages = Substitute.For<ILanguageSwitchService>();
            languages.AvailableLanguages.Returns(all.AvailableLanguages);
            languages.RegionsFor(Arg.Any<string>()).Returns([]);
            languages.SwitchWithGateAsync(Arg.Do<string>(Switched.Add)).Returns(true);
            var view = new LanguagePageView { DataContext = new LanguagePageViewModel(settings, languages, all, () => { }) };
            Window = new Window { Width = 500, Height = 400, Content = view };
            Window.Show();
            Window.UpdateLayout();
            Box = view.GetVisualDescendants().OfType<ComboBox>().First();
            Box.Focus();
        }

        internal void Type(string letters)
        {
            foreach (var letter in letters)
                Window.KeyTextInput(letter.ToString());
        }

        internal string? FocusedRow => (Window.FocusManager?.GetFocusedElement() as ComboBoxItem)?.DataContext is LanguageInfo row ? row.Id : null;

        public void Dispose() => Window.Close();
    }
}
