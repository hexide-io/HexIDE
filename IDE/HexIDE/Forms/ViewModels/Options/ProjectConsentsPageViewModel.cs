using System.Collections.Generic;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HexIDE.Localization;
using HexIDE.Projects;

namespace HexIDE.Forms.ViewModels.Options;

/// <summary>
/// Tools → Options → Outside project folders: what the developer agreed a project may do outside its own folder or on
/// another computer, each kept in the profile, and each forgettable (#5984, #6486). That covers a save writing a file
/// outside its project's or group's folder, and Make and Run with VB6 using a program folder on another computer.
/// </summary>
/// <remarks>
/// <para>
/// It lists and forgets through the same instances the IDE asks (<see cref="OutsideSaveConsent.Profile"/>,
/// <see cref="NetworkOutputConsent.Profile"/>), so a forgotten grant asks again at the next save, Make or Run with no
/// restart. Like the workspace-file grants, a Forget is committed on OK and dropped on Cancel (#2073), and Restore
/// Defaults forgets nothing.
/// </para>
/// <para>
/// Every path shown is the text the consent file holds. Nothing here reads a path, so a grant for a folder on another
/// computer is listed and forgotten without contacting it.
/// </para>
/// </remarks>
public partial class ProjectConsentsPageViewModel : ObservableObject, IOptionsPage
{
    private readonly OutsideSaveConsent saves;
    private readonly NetworkOutputConsent programs;
    private readonly ILocalizationService? localization;
    private readonly List<ProjectConsentGrant> forgotten = [];

    public ObservableCollection<ProjectConsentGrant> Grants { get; } = [];

    /// <summary>True when nothing is kept, so the page says so rather than showing an empty pane.</summary>
    public bool IsEmpty => Grants.Count == 0;

    public ProjectConsentsPageViewModel(ILocalizationService localization)
        : this(OutsideSaveConsent.Profile, NetworkOutputConsent.Profile, localization) { }

    internal ProjectConsentsPageViewModel(OutsideSaveConsent saves, NetworkOutputConsent programs,
        ILocalizationService? localization = null)
    {
        this.saves = saves;
        this.programs = programs;
        this.localization = localization;
        Grants.CollectionChanged += (_, _) => OnPropertyChanged(nameof(IsEmpty));
        LoadFromSettings();
    }

    public string Title => Text("Str.ProjectConsents.Title", "Outside project folders");

    /// <summary>The consents this page lists and forgets. For the composition's test.</summary>
    internal OutsideSaveConsent Saves => saves;

    /// <inheritdoc cref="Saves"/>
    internal NetworkOutputConsent Programs => programs;

    public void LoadFromSettings()
    {
        forgotten.Clear();
        Grants.Clear();
        foreach (var kept in saves.Kept())
            Grants.Add(Row(kept));
        foreach (var kept in programs.Kept())
            Grants.Add(Row(kept));
    }

    public void SaveToSettings()
    {
        foreach (var grant in forgotten)
        {
            if (grant.Kind == KeptConsentKind.Save)
                saves.Forget(grant.Keys);
            else
                programs.Forget(grant.Keys);
        }
        forgotten.Clear();
    }

    /// <summary>
    /// Nothing: a grant is consent the developer gave, not a setting with a factory value, so neither Restore Defaults nor
    /// the dialog's Reset All forgets one. Each grant's own Forget does.
    /// </summary>
    public void RestoreDefaults() { }

    [RelayCommand]
    private void Forget(ProjectConsentGrant grant)
    {
        forgotten.Add(grant);
        Grants.Remove(grant);
    }

    private ProjectConsentGrant Row(KeptConsent kept)
    {
        var use = kept.Kind switch
        {
            KeptConsentKind.Save => Text("Str.ProjectConsents.Save", "A save may write this file"),
            KeptConsentKind.Make => Text("Str.ProjectConsents.Make", "HexIDE may make the program in this folder"),
            KeptConsentKind.Read => Text("Str.ProjectConsents.Read", "A build may open this file"),
            _ => Text("Str.ProjectConsents.Run", "HexIDE may make and start the program in this folder"),
        };
        return new ProjectConsentGrant(kept.Kind, use, kept.Target,
            string.Format(Text("Str.ProjectConsents.For", "For {0}"), kept.Owner),
            string.Format(Text("Str.ProjectConsents.ForgetName", "Forget {0} for {1}"), kept.Target, kept.Owner),
            kept.Keys);
    }

    private string Text(string key, string english) => localization?.GetString(key) ?? english;
}

/// <summary>One kept consent as the page shows it.</summary>
/// <remarks>A class, not a record: two rows that read alike are still two grants, and Forget removes the one clicked.</remarks>
public sealed class ProjectConsentGrant
{
    internal ProjectConsentGrant(KeptConsentKind kind, string use, string target, string owner, string forgetName,
        IReadOnlyList<string> keys)
    {
        Kind = kind;
        Use = use;
        Target = target;
        Owner = owner;
        ForgetName = forgetName;
        Keys = keys;
    }

    /// <summary>What the grant lets the project do.</summary>
    public string Use { get; }

    /// <summary>The file or folder it covers, as the consent file holds it.</summary>
    public string Target { get; }

    /// <summary>The project or group file it was given for, as a "For …" line.</summary>
    public string Owner { get; }

    /// <summary>The Forget button's accessible name, which says which grant it forgets.</summary>
    public string ForgetName { get; }

    internal KeptConsentKind Kind { get; }

    internal IReadOnlyList<string> Keys { get; }
}
