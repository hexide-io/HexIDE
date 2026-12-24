using System;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HexIDE.Debugging;
using HexIDE.IDE;
using HexIDE.Localization;

namespace HexIDE.Forms.ViewModels;

/// <summary>
/// VB6's Quick Watch (Debug → Quick Watch / Shift+F9): what an expression in the code is worth now, with Add to go on
/// watching it (measured, #8481).
/// </summary>
public sealed partial class QuickWatchDialogViewModel : ObservableObject, IDialog
{
    private readonly WatchService _watchService;
    private readonly WatchExpression _watch;

    public QuickWatchDialogViewModel(ILocalizationService localization, WatchService watchService, WatchExpression watch,
        string context, string value)
    {
        _watchService = watchService;
        _watch = watch;
        Context = context;
        Value = value;
        // The menu's own words, without what marks its key: `_Quick Watch...`, or `クイックウォッチ(_Q)...`.
        Title = Mnemonic().Replace(localization.GetString("Str.Menu.Debug.QuickWatch"), "").TrimEnd('.', '…', ' ');
    }

    public string Title { get; }
    public string Context { get; }
    public string Expression => _watch.Expression;
    public string Value { get; }

    public bool CanResize => false;
    public event Action<bool>? CloseRequested;

    [RelayCommand]
    private void Add()
    {
        _watchService.Add(_watch);
        CloseRequested?.Invoke(true);
    }

    [RelayCommand]
    private void Cancel() => CloseRequested?.Invoke(false);

    [GeneratedRegex(@"\s*\(_\w\)|_")]
    private static partial Regex Mnemonic();
}
