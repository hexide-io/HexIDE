using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Utils;
using PropertyChanged.SourceGenerator;

namespace HexIDE.Forms.ViewModels;

public partial class ReferencesViewModel : ObservableObject, IDialog
{
    /// <summary>
    /// The rows VB6 heads the list with, checked and fixed, which no project lists: its file has no line for them
    /// (measured, docs/vb6-fidelity-oracle/the-references-dialogs-fixed-rows.md "The References dialog's fixed rows").
    /// </summary>
    /// <remarks>
    /// The first used to carry OLE Automation's GUID, and the project's own OLE Automation reference was left out of
    /// the list as if it were that row. OK then kept only the rows that were not fixed, so it dropped the reference,
    /// and the next save wrote the project without it (#1026).
    /// </remarks>
    private static readonly string[] BuiltInNames =
    [
        "Visual Basic For Applications",
        "Visual Basic runtime objects and procedures",
        "Visual Basic objects and procedures",
    ];

    public string Title { get; }
    public bool CanResize => true;
    public event Action<bool>? CloseRequested;

    public DelegateCommand OkCommand { get; }
    public DelegateCommand CancelCommand { get; }
    public DelegateCommand BrowseCommand { get; }
    public DelegateCommand MoveUpCommand { get; }
    public DelegateCommand MoveDownCommand { get; }

    public ObservableCollection<ReferencesReferenceViewModel> References { get; } = new();
    [Notify] private ReferencesReferenceViewModel? selectedReference;

    private readonly IWindowManager windowManager;
    private readonly ILocalizationService? localization;

    public ReferencesViewModel(ProjectDefinition definition,
        IReferenceLibraryService libraryService,
        IWindowManager windowManager,
        ILocalizationService? localization = null)
    {
        var projectTitle = string.IsNullOrEmpty(definition.AbsolutePath)
            ? definition.Name
            : Vb6ProjectPaths.FileNameOf(definition.AbsolutePath);
        Title = string.Format(localization?.GetString("Str.Dialog.References.TitleFormat") ?? "References - {0}", projectTitle);
        this.windowManager = windowManager;
        this.localization = localization;

        foreach (var name in BuiltInNames)
            References.Add(ReferencesReferenceViewModel.BuiltIn(name, localization));

        // Every reference the project has, in its order, OLE Automation among them.
        var projectRefGuids = new HashSet<string>(
            definition.References.Select(r => r.Guid),
            StringComparer.OrdinalIgnoreCase);

        foreach (var r in definition.References)
            References.Add(new ReferencesReferenceViewModel(r, isChecked: true, isBuiltIn: false, localization));

        // Available type libraries from the registry that are not already added
        foreach (var avail in libraryService.GetAvailableReferences())
        {
            if (projectRefGuids.Contains(avail.Guid)) continue;
            var r = new VbReference(avail.Guid, avail.Version, avail.Lcid, avail.LibPath, avail.Name);
            References.Add(new ReferencesReferenceViewModel(r, isChecked: false, isBuiltIn: false, localization));
        }

        // VB6 opens on the last checked row (measured).
        selectedReference = References.LastOrDefault(r => r.IsChecked);

        OkCommand = new DelegateCommand(() => CloseRequested?.Invoke(true));
        CancelCommand = new DelegateCommand(() => CloseRequested?.Invoke(false));
        BrowseCommand = new DelegateCommand((Action)(async () => await Browse()));
        MoveUpCommand = new DelegateCommand(MoveUp, CanMoveUp);
        MoveDownCommand = new DelegateCommand(MoveDown, CanMoveDown);
    }

    private void OnSelectedReferenceChanged(ReferencesReferenceViewModel? oldValue, ReferencesReferenceViewModel? newValue)
    {
        MoveUpCommand.RaiseCanExecutedChanged();
        MoveDownCommand.RaiseCanExecutedChanged();
    }

    // Nothing moves above the fixed rows: VB6 disables Up on the first row below them (measured).
    private bool CanMoveUp() =>
        selectedReference is { IsBuiltIn: false } && References.IndexOf(selectedReference) > BuiltInNames.Length;

    private bool CanMoveDown() =>
        selectedReference is { IsBuiltIn: false } &&
        References.IndexOf(selectedReference) is var idx && idx >= 0 && idx < References.Count - 1;

    private void MoveUp()
    {
        if (selectedReference == null) return;
        var idx = References.IndexOf(selectedReference);
        if (idx > BuiltInNames.Length)
            References.Move(idx, idx - 1);
        MoveUpCommand.RaiseCanExecutedChanged();
        MoveDownCommand.RaiseCanExecutedChanged();
    }

    private void MoveDown()
    {
        if (selectedReference == null) return;
        var idx = References.IndexOf(selectedReference);
        if (idx >= 0 && idx < References.Count - 1)
            References.Move(idx, idx + 1);
        MoveUpCommand.RaiseCanExecutedChanged();
        MoveDownCommand.RaiseCanExecutedChanged();
    }

    private async Task Browse()
    {
        var files = await windowManager.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = localization?.GetString("Str.Dialog.References.SelectTypeLibrary") ?? "Select Type Library",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Type Libraries") { Patterns = new[] { "*.tlb", "*.olb", "*.dll", "*.exe", "*.ocx" } },
                new FilePickerFileType("All Files") { Patterns = new[] { "*.*" } }
            }
        });

        if (files == null || files.Count == 0) return;
        var path = files[0];

        // If this path is already in the list, just select and check it
        var existing = References.FirstOrDefault(r =>
            string.Equals(r.LibPath, path, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            existing.IsChecked = true;
            SelectedReference = existing;
            return;
        }

        var filename = System.IO.Path.GetFileNameWithoutExtension(path);
        var browsed = new VbReference("{00000000-0000-0000-0000-000000000000}", "1.0", 0, path, filename);
        var vm = new ReferencesReferenceViewModel(browsed, isChecked: true, isBuiltIn: false, localization);
        References.Add(vm);
        SelectedReference = vm;
    }

    public void Apply(ProjectDefinition project)
    {
        project.ReferencesDialogAccepted = true;
        project.ReferencesRead = true;
        project.SetReferences(References
            .Where(r => r.IsChecked && !r.IsBuiltIn)
            .Select(r => new VbReference(r.Guid, r.Version, r.Lcid, r.LibPath, r.Name)));
    }
}

public partial class ReferencesReferenceViewModel
{
    /// <summary>A fixed row: checked, unmovable, and no reference of the project, so it has no GUID.</summary>
    public static ReferencesReferenceViewModel BuiltIn(string name) => BuiltIn(name, null);

    internal static ReferencesReferenceViewModel BuiltIn(string name, ILocalizationService? localization) =>
        new(new VbReference("", "", 9, null, name), isChecked: true, isBuiltIn: true, localization);

    private readonly ILocalizationService? localization;

    public ReferencesReferenceViewModel(VbReference reference, bool isChecked, bool isBuiltIn)
        : this(reference, isChecked, isBuiltIn, null) { }

    internal ReferencesReferenceViewModel(VbReference reference, bool isChecked, bool isBuiltIn,
        ILocalizationService? localization)
    {
        this.localization = localization;
        Guid = reference.Guid;
        Version = reference.Version;
        Lcid = reference.Lcid;
        LibPath = reference.LibPath;
        Name = reference.Name ?? reference.Guid;
        IsChecked = isChecked;
        IsBuiltIn = isBuiltIn;
    }

    public string Guid { get; }
    public string Version { get; }
    public int Lcid { get; }
    public string? LibPath { get; }
    public string Name { get; }
    public bool IsBuiltIn { get; }

    [Notify] private bool isChecked;

    public string Location => LibPath ?? (IsBuiltIn ? "built-in" : "");
    public string Language
    {
        get
        {
            var (key, english) = LanguageText(Lcid);
            return key is null ? english : localization?.GetString(key) ?? english;
        }
    }

    // Only 0, 9 and 0x409 are measured: docs/vb6-fidelity-oracle/the-references-dialogs-fixed-rows.md,
    // "The References dialog's Language line follows the library's LCID".
    internal static (string? Key, string English) LanguageText(int lcid) => lcid switch
    {
        0 => ("Str.Dialog.References.LanguageStandard", "Standard"),
        9 => ("Str.Dialog.References.LanguageEnglishStandard", "English/Standard"),
        0x409 => ("Str.Dialog.References.LanguageEnglishUnitedStates", "English/United States"),
        _ => (null, CultureLanguageText(lcid) ?? $"0x{lcid:X}")
    };

    private static string? CultureLanguageText(int lcid)
    {
        // The upper bits select a sort order. The default and custom LCIDs have no fixed culture.
        var cultureLcid = lcid & 0xffff;
        if (cultureLcid is 0 or 0x0C00 or 0x1000)
            return null;

        CultureInfo culture;
        try
        {
            // Windows' old ids for Simplified and Traditional Chinese. By number they give zh-CHS and zh-CHT, which .NET on
            // Linux calls specific cultures and names as Chinese/CHS and Chinese/CHT.
            culture = cultureLcid switch
            {
                0x0004 => CultureInfo.GetCultureInfo("zh-Hans"),
                0x7C04 => CultureInfo.GetCultureInfo("zh-Hant"),
                _ => CultureInfo.GetCultureInfo(cultureLcid)
            };
        }
        catch (CultureNotFoundException)
        {
            return null;
        }

        if (culture.Name.Length == 0)
            return null;
        if (culture.IsNeutralCulture)
            return $"{culture.EnglishName}/Standard";

        var language = culture;
        for (var parent = culture.Parent; parent.Name.Length != 0; parent = parent.Parent)
        {
            if (parent.IsNeutralCulture)
                language = parent;
        }

        var region = CultureCatalog.CountryDisplayName(culture, missingRegionFallback: "");
        return language.IsNeutralCulture && region.Length != 0 ? $"{language.EnglishName}/{region}" : null;
    }
}
