using Avalonia.Controls;
using Avalonia.Rendering.Composition;
using HexIDE.Addins;
using HexIDE.Dialogs;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.IDE;
using HexIDE.Printing;
using HexIDE.Themes;
using HexIDE.VisualDesigner;
using Serilog;

namespace HexIDE.Looks;

/// <summary>Why the look a person chose isn't the one they see.</summary>
internal enum LookFallback
{
    /// <summary>The IDE started in recovery mode, which loads no look.</summary>
    Recovery,

    /// <summary>The IDE was started with <c>--look none</c>.</summary>
    StartedWithout,

    /// <summary>Nothing installed, trusted and enabled offered it this time.</summary>
    NotOffered,

    /// <summary>The IDE ended before drawing anything the last time it started with it.</summary>
    FailedLastStart,

    /// <summary>A high-contrast colour theme is active.</summary>
    HighContrast,

    /// <summary>It was built for another version of the UI framework.</summary>
    Incompatible,

    /// <summary>Checking it failed, which says nothing about the look but leaves it in doubt.</summary>
    CheckFailed,

    /// <summary>The start couldn't be marked, so a crash couldn't be remembered.</summary>
    NotGuarded,

    /// <summary>The programs being written run inside the IDE's own window, where a look would reach them.</summary>
    SingleWindow,
}

/// <summary>
/// Applies the look the person chose (#7491, <c>ide-looks</c>): once, at start-up, to the main window, and from then on to each of
/// the IDE's dialogs and floating tools as it's made. When anything about the look is in doubt, the core look stays.
/// </summary>
internal sealed class LookService(ISettingsService settings, AddinLookService offered, IThemeService themes, LookStartMark starts,
    DockFactoryReference docks)
{
    // The dialogs a look may restyle. A dialog that isn't here keeps the core look, so a new one does until someone decides, and
    // LookActivationTests asks. None may be a security prompt, and those that could be are asked again as they open.
    private static readonly HashSet<Type> Dialogs =
    [
        typeof(AddProcedureViewModel), typeof(AddWatchDialogViewModel), typeof(ChooseRunnerViewModel), typeof(ComponentsViewModel),
        typeof(ExportPreviewDialogViewModel), typeof(FileConflictViewModel), typeof(FindReplaceViewModel), typeof(LanguageRevertGateViewModel),
        typeof(MakeProjectGroupViewModel), typeof(NewProjectViewModel), typeof(OptionsViewModel), typeof(PrintScopeViewModel),
        typeof(PrintSetupViewModel), typeof(ProcedureAttributesViewModel), typeof(ProjectPropertiesViewModel), typeof(QuickWatchDialogViewModel),
        typeof(RecoveryDialogViewModel),
        typeof(ReferencesViewModel), typeof(RuntimeErrorViewModel), typeof(SaveChangesViewModel), typeof(MenuEditorViewModel),
        typeof(MessageBox), typeof(InputBox), typeof(AboutDialog), typeof(FontDialog),
    ];

    /// <summary>The look applied this run, or null for the core look.</summary>
    internal RegisteredLook? Active { get; private set; }

    /// <summary>Why the chosen look wasn't applied, with what the reason needs said, or null when it was or none is chosen.</summary>
    internal (string Look, LookFallback Reason, string? Detail)? Fallback { get; private set; }

    /// <summary>
    /// Applies the chosen look to <paramref name="main"/>. Called once, when every add-in that can has registered its look and
    /// before the window is shown.
    /// </summary>
    /// <param name="main">The main window.</param>
    /// <param name="recovery">Whether this is a recovery session.</param>
    /// <param name="without">Whether the IDE was started with <c>--look none</c>.</param>
    internal void Start(Window main, bool recovery, bool without = false)
    {
        if (ChosenIn(settings) is not { Length: > 0 } id)
            return;
        RegisteredLook look = null!;
        (LookFallback Reason, string? Detail)? refused;
        try
        {
            refused = Decide(id, recovery, without, out look);
        }
        // Whatever it is: nothing else catches it, so it would stop the IDE from starting, now and at every start after.
        catch (Exception ex)
        {
            Log.Error(ex, "Looks: {Look} couldn't be checked", id);
            refused = (LookFallback.CheckFailed, ex.Message);
        }
        if (refused is { } fallback)
        {
            Fallback = (id, fallback.Reason, fallback.Detail);
            Log.Warning("Looks: {Look} wasn't applied, and the core look is used: {Reason} {Detail}", id, fallback.Reason, fallback.Detail);
            return;
        }

        LookScope.Give(main, look);
        Active = look;
        if (docks.Value is { } factory)
            factory.DressFloating = window => LookScope.Give(window, look);
        main.Opened += OnOpened;
        // Whoever can't use the IDE for its look can't read Options either, but may read this.
        Log.Information("Looks: applied {Look} from {Owner}. If it makes the IDE unusable, start it with --look none", id, look.Origin.Title);

        async void OnOpened(object? sender, EventArgs e)
        {
            main.Opened -= OnOpened;
            // The batch that holds the window's first drawing. A look that ends the process while it's drawn leaves the mark.
            if (ElementComposition.GetElementVisual(main)?.Compositor is { } compositor)
                await compositor.RequestCompositionBatchCommitAsync().Rendered;
            starts.End();
        }
    }

    /// <summary>The looks a person can choose from.</summary>
    internal IReadOnlyList<RegisteredLook> Offered => offered.Looks;

    /// <summary>
    /// The person has chosen a look, or none, so what this start found no longer counts: a look that failed gets another try. The
    /// choice applies at the next start.
    /// </summary>
    internal void Chosen()
    {
        Fallback = null;
        // The choice stands either way. A mark that couldn't be read now can't be at the next start, which keeps the core look then.
        try { starts.Forget(); }
        catch (Exception ex) { Log.Warning(ex, "Looks: the marks of failed starts couldn't be cleared"); }
    }

    /// <summary>
    /// The look <paramref name="settings"/> names, or empty for none. Text that isn't the shape of an id is none: it could name nothing,
    /// and Options shows the id of a look that isn't there.
    /// </summary>
    internal static string ChosenIn(ISettingsService settings) => LookRules.IsLookId(settings.ActiveLook) ? settings.ActiveLook : "";

    /// <summary>The IDE is closing as asked, which is no failure of the look's, whether or not it drew anything.</summary>
    internal void End() => starts.End();

    private (LookFallback Reason, string? Detail)? Decide(string id, bool recovery, bool without, out RegisteredLook look)
    {
        look = null!;
        if (recovery)
            return (LookFallback.Recovery, null);
        // Before the marks are read: with no look tried, this start says nothing about one.
        if (without)
            return (LookFallback.StartedWithout, null);
        if (Static.SingleView)
            return (LookFallback.SingleWindow, null);
        if (offered.Looks.FirstOrDefault(each => each.Id == id) is not { } found)
            return (LookFallback.NotOffered, null);
        if (starts.Failed(id))
            return (LookFallback.FailedLastStart, null);
        if (themes.ActiveTheme is "HighContrastLight" or "HighContrastDark")
            return (LookFallback.HighContrast, null);
        if (LookCompatibility.Refusal(found.Source) is { } incompatible)
            return (LookFallback.Incompatible, incompatible);
        // Again, on what's about to be applied: its code could have kept hold of a theme and changed it since it registered.
        var core = LookRules.CoreThemes();
        if (found.Themes.SelectMany(theme => LookRules.Refusals(theme.Key, theme.Value, core)).FirstOrDefault() is { } changed)
            return (LookFallback.Incompatible, changed);
        try { starts.Begin(id); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return (LookFallback.NotGuarded, ex.Message); }
        look = found;
        return null;
    }

    /// <summary>
    /// Gives the active look to a dialog of the IDE's that's about to be shown, unless it's one that keeps the core look: any that
    /// asks a security question, and any not on the list.
    /// </summary>
    internal void Dress(Window dialog)
    {
        if (Active is not { } look || dialog.Content is not { } content || !Dialogs.Contains(content.GetType())
            || content is ISecurityPrompt { IsSecurityPrompt: true } or MessageBox { IsSecurityPrompt: true })
            return;
        LookScope.Give(dialog, look);
    }

    /// <summary>Whether a dialog that shows <paramref name="content"/> may take a look.</summary>
    internal static bool MayDress(Type content) => Dialogs.Contains(content);
}
