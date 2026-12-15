using HexIDE.Localization;
using PropertyChanged.SourceGenerator;

namespace HexIDE.Printing;

internal enum PrintRange { Selection, Module, Project }

internal sealed partial class PrintScopeViewModel : IDialog
{
    public string Title { get; }
    public bool CanResize => false;
    public event Action<bool>? CloseRequested;
    public bool CanSelect { get; }
    public bool CanPrintModule { get; }
    public bool CanPrintProject { get; }
    public DelegateCommand SetupCommand { get; }
    public DelegateCommand AcceptCommand { get; }
    public DelegateCommand CancelCommand { get; }

    [Notify] private bool lineNumbers;
    [Notify, AlsoNotify(nameof(UseSelection), nameof(UseModule), nameof(UseProject))]
    private PrintRange range;

    public bool UseSelection
    {
        get => Range == PrintRange.Selection;
        set { if (value && CanSelect) Range = PrintRange.Selection; }
    }

    public bool UseModule
    {
        get => Range == PrintRange.Module;
        set { if (value && CanPrintModule) Range = PrintRange.Module; }
    }

    public bool UseProject
    {
        get => Range == PrintRange.Project;
        set { if (value && CanPrintProject) Range = PrintRange.Project; }
    }

    internal PrintScopeViewModel(PrintContext context, bool hasSelection, bool lineNumbers,
        ILocalizationService localization, Func<bool, Task<bool?>> showSetup)
    {
        Title = localization.GetString("Str.Print.Title");
        CanSelect = hasSelection;
        CanPrintModule = context.Module is not null;
        CanPrintProject = context.HasProject;
        this.lineNumbers = lineNumbers;
        range = CanPrintProject && context.PreferProject ? PrintRange.Project
            : CanSelect ? PrintRange.Selection
            : CanPrintModule ? PrintRange.Module : PrintRange.Project;
        SetupCommand = new DelegateCommand(async () =>
        {
            if (await showSetup(LineNumbers) is { } accepted)
                LineNumbers = accepted;
        });
        AcceptCommand = new DelegateCommand(() => CloseRequested?.Invoke(true),
            () => CanSelect || CanPrintModule || CanPrintProject);
        CancelCommand = new DelegateCommand(() => CloseRequested?.Invoke(false));
    }
}
