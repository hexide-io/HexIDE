using System.Threading.Tasks;

namespace HexIDE.IDE;

/// <summary>
/// What a run engine asks of the IDE that hosts a running program (#4066, step 2a of the run side of #3411's split): the
/// single-view form window, CommonDialog's dialogs, the engine's failure texts, and where a program's printed documents go
/// (#7107). A program's MsgBox and InputBox are the engine's own, shown in windows <see cref="IProgramDialogWindows"/> makes
/// (#5616). #4068 completes operation 1.
/// </summary>
/// <remarks>
/// An engine outside this repository inherits exactly this surface, so it stays to these operations: no other window, service
/// locator, event bus or localization lookup (the supervisor's condition on #3411's shape). A new need is a new operation
/// with its own case, not a passthrough.
/// </remarks>
public interface IProgramHost
{
    /// <summary>Make the host window for one form. The runtime receives only that form's own window.</summary>
    IHostedForm CreateForm(HostedFormRequest request);

    /// <summary>A CommonDialog's ShowOpen or ShowSave. Null when cancelled.</summary>
    Task<VbFileDialogAnswer?> FileDialog(VbFileDialogRequest request);

    /// <summary>A CommonDialog's ShowPrinter. False when cancelled.</summary>
    Task<bool> PrintDialog();

    /// <summary>A CommonDialog's ShowColor, from an initial colour. Null when cancelled.</summary>
    Task<int?> ColorDialog(int initial);

    /// <summary>A CommonDialog's ShowFont. Null when cancelled.</summary>
    Task<VbFontChoice?> FontDialog(VbFontChoice initial);

    /// <summary>The text for a startup form that failed to load, in the IDE's language.</summary>
    string StartupFormFailedToLoad(string formName, string description);

    /// <summary>The heading for a construct the engine doesn't implement yet, in the IDE's language.</summary>
    string NotImplementedYet { get; }

    /// <summary>
    /// The heading for controls HexIDE leaves out by design, in the IDE's language, or null to use
    /// <see cref="NotImplementedYet"/> (#7025).
    /// </summary>
    string? NotRunByDesign => null;

    /// <summary>The IDE's refusal to run an MDI form until its runtime is implemented (#5313).</summary>
    string MDIFormNotImplemented { get; }

    /// <summary>The IDE's refusal to expand a project UserControl past a limit, or null to use the engine's text.</summary>
    string? UserControlLimitExceeded(string controlName, string controlType, bool nesting, int maxLevels, int maxControls) => null;

    /// <summary>Shows why content in a form preview could not be drawn, in the IDE's preview error dialog.</summary>
    Task PreviewDrawingRefused(string reason) => Task.CompletedTask;

    /// <summary>
    /// The folder a running program's printed documents are saved in, as an absolute path, or null when the host offers
    /// none, and the Printer then refuses to save (#7107). Asked once, at the run's first <c>EndDoc</c>, so a run that never
    /// prints makes nothing. The host makes the folder and holds it from then until the run ends.
    /// </summary>
    string? PrintedDocumentsFolder() => null;

    /// <summary>
    /// A document the program printed and saved in that folder (#7107). The host checks the name itself, and rebuilds the
    /// path from its own folder, before it shows or opens anything: a reported name is never used as a path.
    /// </summary>
    void DocumentPrinted(PrintedDocumentReport report)
    {
    }
}
