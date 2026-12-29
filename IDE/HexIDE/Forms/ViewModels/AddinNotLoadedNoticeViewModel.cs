using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using HexIDE.Addins;
using HexIDE.IDE;
using HexIDE.Localization;

namespace HexIDE.Forms.ViewModels;

/// <summary>
/// Says once, after the start, which add-ins HexIDE didn't load, why, and what to do about each (#8628). It grants nothing and
/// offers no way to load one. Options → Add-Ins goes on showing them. True asks for that page.
/// </summary>
public sealed partial class AddinNotLoadedNoticeViewModel(IReadOnlyList<(AddinInfo Info, AddinStatus Status)> addins,
    ILocalizationService localization) : IDialog
{
    /// <summary>The most characters of one reason the notice shows. HexIDE's own words are far shorter; a path or a name in
    /// one comes from the package.</summary>
    internal const int MaxReasonLength = 400;

    /// <summary>One add-in, as shown. Its name and folder are the package's own claims, which nothing has verified.</summary>
    public sealed record Row(string Name, string Folder, string Reason);

    public string Title => localization.GetString("Str.Dialog.AddinNotLoaded.Title");
    public bool CanResize => false;
    public event Action<bool>? CloseRequested;

    public IReadOnlyList<Row> Addins { get; } =
    [
        .. addins.Select(addin =>
        {
            var folder = Path.GetFileName(addin.Info.AssemblyPath);
            return new Row(AddinRevokedNoticeViewModel.Shown(string.IsNullOrWhiteSpace(addin.Info.Title) ? folder : addin.Info.Title),
                string.Format(localization.GetString("Str.Dialog.AddinNotLoaded.Folder"), AddinRevokedNoticeViewModel.Shown(folder)),
                AddinRevokedNoticeViewModel.Cut(Reason(addin.Info, addin.Status, localization), MaxReasonLength));
        }),
    ];

    [RelayCommand] private void OpenOptions() => CloseRequested?.Invoke(true);
    [RelayCommand] private void Close() => CloseRequested?.Invoke(false);

    // A root this HexIDE doesn't know may be a newer one's or a forged one, so that reason never says to update HexIDE.
    private static string Reason(AddinInfo info, AddinStatus status, ILocalizationService localization) => status switch
    {
        AddinStatus.Revoked => localization.GetString("Str.Dialog.AddinNotLoaded.Revoked"),
        AddinStatus.Untrusted when info.UnrecognisedRootIsRetired => localization.GetString("Str.Dialog.AddinNotLoaded.RetiredRoot"),
        AddinStatus.Untrusted when info.UnrecognisedRootFingerprint is not null =>
            localization.GetString("Str.Dialog.AddinNotLoaded.UnrecognisedRoot"),
        AddinStatus.Untrusted => localization.GetString("Str.Dialog.AddinNotLoaded.Unverified"),
        _ => (info.CompatibilityMessage ?? info.LoadError) is { } message
            ? string.Format(localization.GetString(message.Key), message.Arguments)
            : localization.GetString("Str.Dialog.AddinNotLoaded.Failed"),
    };
}
