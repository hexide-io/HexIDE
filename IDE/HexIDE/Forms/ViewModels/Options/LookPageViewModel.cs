using CommunityToolkit.Mvvm.ComponentModel;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Looks;

namespace HexIDE.Forms.ViewModels.Options;

/// <summary>A look in the list, by its id, or the core look with an empty one.</summary>
internal sealed partial class LookChoice(string id, string? nameKey) : ObservableObject
{
    public string Id { get; } = id;

    [ObservableProperty] private string _name = id;

    // One nothing offers has no name to look up, so it goes by its id.
    internal void Translate(ILocalizationService localization)
    {
        if (nameKey is not null)
            Name = localization.GetString(nameKey);
    }

    public override string ToString() => Name;
}

/// <summary>
/// Environment &#8594; Look (#7491, <c>ide-looks</c>): which look the IDE's chrome has from its next start, and why the chosen one
/// isn't in use when it isn't.
/// </summary>
/// <remarks>
/// After a start that failed with the chosen look, the list shows the core look, which is what's in use. So choosing the look again
/// is a choice like any other, and is what gives it another try.
/// </remarks>
internal sealed partial class LookPageViewModel : ObservableObject, IOptionsPage, IDisposable
{
    private readonly ISettingsService settings;
    private readonly LookService looks;
    private readonly ILocalizationService localization;
    private bool loading;
    private bool changed;

    internal LookPageViewModel(ISettingsService settings, LookService looks, ILocalizationService localization)
    {
        (this.settings, this.looks, this.localization) = (settings, looks, localization);
        List<LookChoice> choices = [new("", "Str.Options.Look.Standard"), .. looks.Offered.Select(look => new LookChoice(look.Id, look.NameKey))];
        if (choices.All(choice => choice.Id != LookService.ChosenIn(settings)))
            choices.Add(new(LookService.ChosenIn(settings), null));
        Choices = choices;
        _selectedLook = choices[0];
        Translate();
        localization.LanguageChanged += Translate;
        LoadFromSettings();
    }

    /// <summary>Whether there's a look to choose, or one was chosen that isn't there. With neither, the page would say nothing.</summary>
    internal static bool HasChoice(ISettingsService settings, LookService looks) =>
        !Static.SingleView && (looks.Offered.Count > 0 || LookService.ChosenIn(settings).Length > 0);

    public string Title => "Look";

    public IReadOnlyList<LookChoice> Choices { get; }

    [ObservableProperty] private LookChoice _selectedLook;

    /// <summary>Why the chosen look isn't in use, or null.</summary>
    [ObservableProperty] private string? _notice;

    partial void OnSelectedLookChanged(LookChoice value)
    {
        if (!loading)
            changed = true;
    }

    public void LoadFromSettings()
    {
        loading = true;
        SelectedLook = Refused?.Reason == LookFallback.FailedLastStart ? Choices[0] : Choices.First(choice => choice.Id == LookService.ChosenIn(settings));
        loading = false;
        changed = false;
    }

    public void SaveToSettings()
    {
        if (!changed)
            return;
        settings.ActiveLook = SelectedLook.Id;
        looks.Chosen();
    }

    public void RestoreDefaults()
    {
        SelectedLook = Choices.FirstOrDefault(choice => choice.Id == SettingsDefaults.ActiveLook) ?? Choices[0];
        // After a failed start it's what the list shows already, while the setting still names the look that failed.
        changed |= SelectedLook.Id != LookService.ChosenIn(settings);
    }

    public void Dispose() => localization.LanguageChanged -= Translate;

    // Only what this start found about the look that's still chosen.
    private (string Look, LookFallback Reason, string? Detail)? Refused =>
        looks.Fallback is { } fallback && fallback.Look == LookService.ChosenIn(settings) ? fallback : null;

    private void Translate()
    {
        foreach (var choice in Choices)
            choice.Translate(localization);
        Notice = Refused is { } refused && NoticeKey(refused.Reason) is { } key
            ? string.Format(localization.GetString(key), Choices.First(choice => choice.Id == refused.Look).Name)
            : null;
    }

    // Every string here is written out, so a search for one finds it.
    internal static string? NoticeKey(LookFallback reason) => reason switch
    {
        LookFallback.StartedWithout => "Str.Options.Look.Notice.StartedWithout",
        LookFallback.NotOffered => "Str.Options.Look.Notice.NotOffered",
        LookFallback.FailedLastStart => "Str.Options.Look.Notice.FailedLastStart",
        LookFallback.HighContrast => "Str.Options.Look.Notice.HighContrast",
        LookFallback.Incompatible => "Str.Options.Look.Notice.Incompatible",
        LookFallback.CheckFailed or LookFallback.NotGuarded => "Str.Options.Look.Notice.NotChecked",
        // Neither reaches the page: recovery mode reads no settings, so none is chosen, and there's no page with one window.
        LookFallback.Recovery or LookFallback.SingleWindow => null,
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, null),
    };
}
