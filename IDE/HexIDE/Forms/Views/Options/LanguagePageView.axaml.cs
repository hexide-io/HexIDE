using System.Globalization;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using HexIDE.Localization;

namespace HexIDE.Forms.Views.Options;

public partial class LanguagePageView : UserControl
{
    private const long PauseBetweenWords = 1000; // milliseconds

    private string typed = "";
    private long typedAt;

    public LanguagePageView()
    {
        InitializeComponent();
        LanguageBox.AddHandler(TextInputEvent, GoToLanguage, RoutingStrategies.Tunnel);
    }

    /// <summary>
    /// Goes to the row that begins with the letters typed, and Enter picks it. The box's own search would pick a language at the first
    /// letter, and picking one switches HexIDE to it and asks whether to keep it: "de" would stop at Dansk (#8544).
    /// </summary>
    private void GoToLanguage(object? sender, TextInputEventArgs e)
    {
        if (string.IsNullOrEmpty(e.Text) || char.IsControl(e.Text[0]))
            return;
        var now = Environment.TickCount64;
        if (now - typedAt > PauseBetweenWords)
            typed = "";
        // No name begins with a space, but Space opens the list, and "de" may follow at once.
        if (typed.Length == 0 && string.IsNullOrWhiteSpace(e.Text))
            return;
        e.Handled = true;
        typed += e.Text;
        typedAt = now;

        // A language's own name first, then the English one behind it. Accents don't count: "ce" is Čeština on a keyboard without a č.
        var rows = LanguageBox.Items.OfType<LanguageInfo>().ToList();
        bool Begins(string name) => CultureInfo.InvariantCulture.CompareInfo.IsPrefix(name, typed, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace);
        var index = rows.FindIndex(row => row.Id != "system" && Begins(row.ListName));
        if (index < 0)
            index = rows.FindIndex(row => row.Id != "system" && Begins(row.DisplayName));
        if (index < 0)
            return;
        LanguageBox.IsDropDownOpen = true;
        LanguageBox.ScrollIntoView(index);
        LanguageBox.ContainerFromIndex(index)?.Focus(NavigationMethod.Directional);
    }
}
